using System.ComponentModel.DataAnnotations;
using EditingDomain;
using Immutive.StructuralView;
using Immutive.StructuralView.Editing;

internal static class DeclaredValidation
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static async Task CleanRows()
    {
        var session = BatchModel.StructureSchema.BeginEdit(new([new(7, 1), new(8, 2)]));
        session.EnableValidation();
        BatchRow.Checks = 0;
        Require(session.Validation!.IsValid && BatchRow.Checks == 2, "Cold validation");
        var rows = session.Fields.Rows;
        rows.ByKey(7).Value.Set(-1);
        Require(session.Validation!.Issues.Single().Targets.Single() == "$/Rows/7/Value" &&
            BatchRow.Checks == 3, "Only changed row");
        rows.Move(7, 1);
        Require(session.Validation!.Issues.Single().Targets.Single() == "$/Rows/7/Value", "Moved violation");
        rows.ByKey(7).Value.Revert();
        Require(session.Problems.Count == 0, "Reverted value");
        BatchRow.Checks = 0;
        session.Refresh();
        Require(session.Problems.Count == 0 && BatchRow.Checks == 2, "Refresh discards cache");
        BatchRow.Checks = 0;
        Require(await session.CommitAsync((_, _) => Task.FromResult<BatchModel?>(new([new(7, -1)]))) &&
            BatchRow.Checks == 2, "Commit checks every original row");
        Require(session.Problems.Count == 1, "New snapshot does not inherit prior clean rows");
    }

    public static async Task Run()
    {
        await CleanRows();
        var original = new Shipment(new(10, 20), [new(7, 1m, 1), new(8, 2m, 1)], 0, null);
        var edit = Shipment.StructureSchema.BeginEdit(original);
        Require(edit.Validation is null, "Opt-in");
        edit.EnableValidation();
        edit.ValidateWith(f => [f.Fee.Problem("manual", true)]);
        var window = edit.Fields.Window;
        window.Start.Set(30);
        Task<Shipment?> Deny(Shipment value, CancellationToken token) => throw new Exception("Unexpected save");
        Require(!edit.HasInvalidInput && !await edit.CommitConfirmedAsync(Deny) &&
            edit.Validation!.Issues is [{ Code: "InvalidRange", Targets.Count: 2 }] &&
            edit.Problems.Count == 3 && edit.Problems.Any(p => p.Target == window.Start.Problem("").Target) &&
            edit.Problems.Any(p => p.Target == window.End.Problem("").Target), "Range and manual warning");
        Require(!edit.TryBuild(out _, out var error, e => e is ArgumentOutOfRangeException) &&
            error is ArgumentOutOfRangeException, "TryBuild remains a construction probe");
        var rows = edit.Fields.Parcels;
        rows.ByKey(7).Quantity.Set(0);
        window.Start.SetInput("-", _ => (false, 0));
        Require(edit.HasInvalidInput && edit.Validation!.Issues is [{ Code: "RangeAttribute" }] &&
            !await edit.CommitConfirmedAsync(Deny), "Do not use stale parsed input");
        rows.Move(7, 1);
        Require(edit.Problems.Single(p => !p.Warning).Target == rows.ByKey(7).Quantity.Problem("").Target,
            "Stable address");
        rows.Remove(7);
        rows.Add(new(9, 4m, 0));
        Require(edit.Problems.Single(p => !p.Warning).Target == rows.ByKey(9).Quantity.Problem("").Target,
            "Added row");
        rows.ByKey(9).Quantity.Set(2);
        window.Start.Set(30);
        window.End.Set(40);
        Require(edit.Validation!.IsValid && !await edit.CommitAsync(Deny), "Manual warning preserved");
        using var cancel = new CancellationTokenSource();
        try
        {
            await edit.CommitConfirmedAsync((_, token) =>
            {
                cancel.Cancel();
                return Task.FromCanceled<Shipment?>(token);
            }, cancel.Token);
            throw new Exception("Cancellation lost");
        }
        catch (OperationCanceledException e) when (e.CancellationToken == cancel.Token) { }
        Require(!edit.IsSaving && edit.HasChanges && edit.Original == original, "Cancelled save");
        Require(!await edit.CommitConfirmedAsync((_, _) => Task.FromResult<Shipment?>(null))
            && edit.HasChanges && ReferenceEquals(edit.Original, original), "Conflict retains input");
        Require(await edit.CommitConfirmedAsync((v, _) => Task.FromResult<Shipment?>(v)) &&
            edit.Original.Window.Start == 30 && edit.Original.Window.End == 40 && !edit.HasChanges, "Recovery");

        var probe = Probe.StructureSchema.BeginEdit(new(1));
        probe.EnableValidation();
        int saves = 0;
        Task<Probe?> Save(Probe v, CancellationToken token)
        {
            saves++;
            return Task.FromResult<Probe?>(v);
        }
        Probe.Built = Probe.Rules = Probe.Instances = 0;
        var x = probe.Fields.X;
        x.Set(-1);
        Require(!await probe.CommitConfirmedAsync(Save) && Probe.Built == 0 && saves == 0, "No invalid construction");
        x.Set(5);
        Require(!await probe.CommitAsync(Save) && Probe.Built == 0, "Warning requires confirmation");
        Probe.Rules = 0;
        Require(await probe.CommitConfirmedAsync(Save) && Probe.Built == 1 && saves == 1 &&
            Probe.Rules == 1 && Probe.Instances == 1, "Execute each stage once");
        x = probe.Fields.X;
        x.Set(6);
        Require(!await probe.CommitConfirmedAsync(Save) && probe.Problems.Single().Target == x.Problem("").Target &&
            probe.Validation!.Issues.Single().Code == nameof(IValidatableObject) &&
            Probe.Built == 2 && saves == 1, "Instance error blocks persistence");
        probe.Refresh();
        Require(probe.Problems.Count == 0, "Refresh expires instance results");
        x.Set(7);
        Require(!await probe.CommitConfirmedAsync(Save) && probe.Problems.Single().Message == "Custom" &&
            saves == 1, "Custom attribute must see the built candidate");
        x.Set(2);
        int notifications = 0;
        probe.Changed += (_, _) => notifications++;
        var range = new EditRange([[x.Bind(() => new(EditMode.Editable), i => i.ToString(),
            s => (int.TryParse(s, out var v), v))]]);
        Require(probe.Paste(range, "-1") == PasteResult.Invalid && Probe.Built == 3 &&
            probe.Paste(range, "6") == PasteResult.Invalid && x.Value == 2 && notifications == 0, "Rollback");
        Require(probe.Paste(range, "3") == PasteResult.Applied && notifications == 1, "Paste");
        probe.Revert();
        Require(!probe.HasChanges && probe.Problems is [{ Warning: true }], "Revert");
    }
}

[GenerateStructureSchema("validation-probe"), GenerateStructureEdits]
internal sealed class Probe : IValidatableObject
{
    internal static int Built, Rules, Instances;
    [CheckCandidate]
    public int X { get; }
    public Probe(int x)
    {
        Built++;
        if (x < 0) throw new ArgumentOutOfRangeException(nameof(x));
        X = x;
    }

    [StructureRule(nameof(X))]
    private static bool NonNegative(int x) { Rules++; return x >= 0; }

    [StructureRule(nameof(X), Warning = true)]
    private static bool Preferred(int x) => x != 5;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        Instances++;
        if (X == 6) yield return new("Unavailable", [nameof(X)]);
    }
}


internal sealed class CheckCandidateAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (validationContext.ObjectInstance is not Probe p || !Equals(p.X, value))
            throw new Exception("Wrong instance");
        return p.X == 7 ? new ValidationResult("Custom") : ValidationResult.Success;
    }
}

[GenerateStructureSchema("batch-probe"), GenerateStructureEdits]
internal sealed record BatchModel(System.Collections.Immutable.ImmutableArray<BatchRow> Rows);

internal sealed record BatchRow([property: StructureSchemaKey] int Id, int Value)
{
    internal static int Checks;
    [StructureRule(nameof(Value))]
    private static bool Valid(int value) { Checks++; return value >= 0; }
}

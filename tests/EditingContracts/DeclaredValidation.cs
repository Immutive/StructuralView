using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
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
        await KeyIdentity.Check();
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

    private static async Task RuleParity()
    {
        var schema = Limits.StructureSchema;
        var edit = schema.BeginEdit(new(5, 10, 1));
        edit.EnableValidation();
        edit.EnableHistory(8);
        var f = edit.Fields;
        Limits.IntervalCalls = Limits.CountCalls = 0;
        Require(edit.Validation!.IsValid, "Cold interval");
        f.Count.Set(0);
        Require(edit.Validation!.Issues is [{ Code: "Positive" }] &&
            Limits.IntervalCalls == 1 && Limits.CountCalls == 2, "Unchanged interval skipped");
        f.Start.Set(10);
        Require(edit.Validation!.Issues.Count == 2 && Limits.IntervalCalls == 2 && Limits.CountCalls == 2,
            "Reuse negative result");
        f.Start.SetInput("-", _ => (false, 0));
        Require(edit.Validation!.Issues is [{ Code: "Positive" }], "Invalid text defers dependent rule");
        f.Start.Set(9);
        Require(edit.Validation!.Issues is [{ Code: "Positive" }], "Corrected input");
        Require(edit.Undo() && edit.HasInvalidInput && edit.Redo(), "History invalidates previews");
        static string[] Summary(StructureValidationResult result) => result.Issues.Select(i =>
            $"{i.Code}|{i.Warning}|{i.Message}|{string.Join(",", i.Targets)}").ToArray();
        int comparisons = 0;
        foreach (var start in new[] { 9, 10, 11 })
        foreach (var count in new[] { -1, 0, 1 })
        foreach (var end in new[] { 10, 11 })
        {
            edit.Batch(v => { v.Start.Set(start); v.Count.Set(count); v.End.Set(end); });
            var incremental = edit.Validation!;
            var full = schema.Validate(new Limits(start, end, count), useGeneratedRules: false);
            Require(Summary(incremental).SequenceEqual(Summary(full)) &&
                incremental.IsValid == (start < end && count > 0), "Incremental/full mismatch");
            comparisons++;
        }
        edit.Batch(v => { v.Start.Set(9); v.Count.Set(1); v.End.Set(10); });
        Require(edit.Validation!.IsValid, "Valid correction");
        Limits.IntervalCalls = Limits.CountCalls = 0;
        Require(await edit.CommitAsync((v, _) => Task.FromResult<Limits?>(v)) &&
            Limits.IntervalCalls == 1 && Limits.CountCalls == 1, "Full check at commit");
        Console.WriteLine($"Incremental validation: {comparisons} full comparisons");
    }

    public static void Measure(bool annotations)
    {
        static void Sample(string label, Action<int> operation)
        {
            var times = new double[7];
            var bytes = new long[7];
            for (int i = 0; i < 9; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                operation(i);
                var ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (i < 2) continue;
                times[i - 2] = ms;
                bytes[i - 2] = allocated;
            }
            Console.WriteLine($"{label}: {times.Order().ElementAt(3):F4} ms, {bytes.Order().ElementAt(3)} B");
        }

        if (annotations)
        {
            var data = PlainTable.Create(10000);
            var marked = MarkedTable.Create(10000);
            Sample("Annotations: default", _ => Require(PlainTable.StructureSchema.BeginEdit(data).Problems.Count == 0, "Default rows"));
            Sample("Annotations: explicit", _ => Require(MarkedTable.StructureSchema.BeginEdit(marked).Problems.Count == 0, "Explicit rows"));
        }

        foreach (bool full in new[] { false, true })
        {
            if (annotations)
            {
                var model = new AnnotatedTable([.. Enumerable.Range(1, 10000)
                    .Select(id => new AnnotatedRow(id, 1, "Box"))]);
                if (!full)
                    Sample("Snapshot", _ =>
                    {
                        BatchRow.Checks = 0;
                        Require(AnnotatedTable.StructureSchema.Validate(model).IsValid && BatchRow.Checks == 10000,
                            "Full snapshot");
                    });
                var annotated = AnnotatedTable.StructureSchema.BeginEdit(model);
                RunSample(annotated, i => annotated.Fields.Rows.ByKey(i).Value, full);
            }
            else
            {
                var session = BatchModel.StructureSchema.BeginEdit(new([.. Enumerable.Range(1, 10000)
                    .Select(id => new BatchRow(id, 1))]));
                RunSample(session, i => session.Fields.Rows.ByKey(i).Value, full);
            }
        }

        static void RunSample<T, F>(EditSession<T, F> session, Func<int, EditField<int>> field, bool full) where T : class
        {
            session.EnableValidation();
            var first = field(1);
            var range = new EditRange([.. Enumerable.Range(1, 50).Select(i => new[] {
                field(i).Bind(() => new(EditMode.Editable), x => x.ToString(), s => (int.TryParse(s, out var n), n))
            })]);
            string[] blocks = [string.Join("\n", Enumerable.Repeat("2", 50)), string.Join("\n", Enumerable.Repeat("3", 50))];
            Require(session.Validation!.IsValid, "Initial scan");
            Sample(full ? "Full preview" : "Incremental preview", i =>
            {
                first.Set(2 + i % 2);
                if (full) session.Refresh();
                BatchRow.Checks = 0;
                Require(session.Validation!.IsValid && BatchRow.Checks == (full ? 10000 : 1), "Work count");
            });
            if (full) return;
            Sample("Paste 50", i =>
            {
                BatchRow.Checks = 0;
                Require(session.Paste(range, blocks[i % 2]) == PasteResult.Applied && BatchRow.Checks == 10000,
                    "Full check on paste");
            });
        }
    }

    private static async Task OriginalRows()
    {
        var session = RewriteBatch.StructureSchema.BeginEdit(new([new(7, 1), new(8, 2)], false));
        session.EnableValidation();
        var first = session.Fields.Rows.ByKey(7).Value;
        first.Set(-1);
        var target = session.Problems.Single().Target;
        first.Revert();
        session.Fields.Rewrite.Set(true);
        BatchRow.Checks = 0;
        Require(!await session.CommitAsync((_, _) => throw new Exception("Invalid replacement saved")) &&
            session.Problems.Single().Target == target && target.Length > 0 && BatchRow.Checks == 3,
            "Revalidate a replacement row and preserve its address");

        var cases = WindowTable.StructureSchema.BeginEdit(new([new(2, 3, 2), new(1, 5, 5)]));
        cases.EnableValidation();
        Require(cases.Validation!.Issues.SelectMany(x => x.Targets).SequenceEqual(
            new[] { "$/Rows/2/Start", "$/Rows/2/End", "$/Rows/1/Start", "$/Rows/1/End" }) &&
            cases.Problems.Select(x => x.Target).Distinct().Count() == 4 &&
            cases.Problems.All(x => x.Warning && x.Code == "Interval" && x.Message == "Order"),
            "Original rows preserve warning order, both targets and addresses");

        var ranged = RangedTable.StructureSchema.BeginEdit(new([new(1, 0)]));
        ranged.EnableValidation();
        Require(ranged.Validation!.Issues is [{ Code: "RangeAttribute" }], "Keep attribute validation");
    }

    private static void DataOnlyRows()
    {
        var data = PlainTable.Create(512);
        var marked = MarkedTable.Create(512);
        // Compare fresh sessions on the same thread after warming metadata. No timing threshold.
        // 同じスレッドでメタデータを準備した後、新規セッションの割り当てを相対比較する。
        static long Scan(Func<int> count)
        {
            Require(count() == 0, "Warm-up");
            long start = GC.GetAllocatedBytesForCurrentThread();
            Require(count() == 0, "Unexpected row error");
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
        long a = Scan(() => PlainTable.StructureSchema.BeginEdit(data).Problems.Count);
        long b = Scan(() => MarkedTable.StructureSchema.BeginEdit(marked).Problems.Count);
        Require(a < 2 * b, $"Attribute-only rows took the slow path: {a} vs {b} bytes");
        var invalid = new PlainTable([new(7, 0, ""), new(8, 100, "abcdef")]);
        var draft = PlainTable.StructureSchema.BeginEdit(invalid);
        static IEnumerable<string> Messages(StructureValidationResult result) =>
            result.Issues.Select(i => $"{i.Targets.Single()}:{i.Code}:{i.Message}");
        Require(draft.Problems.Count == 4 &&
            Messages(draft.Validation!).SequenceEqual(Messages(PlainTable.StructureSchema.Validate(invalid))),
            "Unmarked row failures differ from the snapshot");
        draft.Fields.Rows.ByKey(7).Value.Set(1);
        Require(draft.Problems.Count == 3, "Re-evaluate modified unmarked row");
    }

    private static void AnnotationParity()
    {
        static string[] Summary(StructureValidationResult result) => result.Issues.Select(issue =>
            $"{issue.Code}:{string.Join(",", issue.Targets)}:{issue.Warning}:{issue.Message}").ToArray();

        static IEnumerable<string> Standard(AnnotatedRow row)
        {
            foreach (var name in new[] { nameof(row.Name), nameof(row.Value) })
            {
                var property = typeof(AnnotatedRow).GetProperty(name)!;
                var context = new ValidationContext(row) { MemberName = name };
                foreach (var attr in property.GetCustomAttributes<ValidationAttribute>())
                    if (attr.GetValidationResult(property.GetValue(row), context) is { } error)
                        yield return $"{attr.GetType().Name}:$/Rows/{row.Id}/{name}:False:{error.ErrorMessage}";
            }
            if (row.Value == 42) yield return $"Valid:$/Rows/{row.Id}/Value:False:Valid";
        }

        var schema = AnnotatedTable.StructureSchema;
        int id = 0;
        var table = new AnnotatedTable([.. from value in new[] { 0, 1, 42, 99, 100 }
            from name in new string?[] { null, "", "  ", "a", "ab", "12345", "123456", "😀" }
            select new AnnotatedRow(++id, value, name)]);
        var edit = schema.BeginEdit(table);
        edit.EnableValidation();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var language in new[] { "en-US", "ja-JP" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                edit.Refresh();
                var expected = table.Rows.SelectMany(Standard).ToArray();
                Require(Summary(schema.Validate(table, useGeneratedRules: false)).SequenceEqual(expected) &&
                    Summary(edit.Validation!).SequenceEqual(expected),
                    "Attribute order, message, code, severity and path");
                Require(edit.Problems.Count == expected.Length && edit.Problems.All(p => p.Target.Length > 0),
                    "Capture must preserve addresses without duplicating violations");
                var bounds = BoundsTable.StructureSchema.BeginEdit(new([new(1, null), new(2, 0), new(3, 0.5), new(4, 1)]));
                bounds.EnableValidation();
                Require(bounds.Validation!.Issues.Select(i => i.Targets.Single()).SequenceEqual(
                    new[] { "$/Rows/2/Ratio", "$/Rows/4/Ratio" }) &&
                    bounds.Problems.All(p => p.Message == ValidationMessages.Bounds),
                    "Nullable exclusive bounds and localized resource");
            }
        }
        finally { CultureInfo.CurrentUICulture = previous; }

        var fix = schema.BeginEdit(new([new(1, 0, "ok"), new(2, 2, null)]));
        fix.EnableValidation();
        Require(fix.Problems.Count == 2, "Two invalid originals");
        fix.Fields.Rows.ByKey(1).Value.Set(1);
        fix.Fields.Rows.ByKey(2).Name.Set("OK");
        Require(fix.Validation!.IsValid, "Draft corrections replace original errors");
        fix.Revert();
        Require(fix.Problems.Count == 2, "Revert restores original errors");
        var custom = CustomTable.StructureSchema.BeginEdit(new([new(1, null), new(2, "ok")]));
        custom.EnableValidation();
        Require(custom.Validation!.IsValid, "Derived attributes must wait for an instance");
        Require(CustomTable.StructureSchema.Validate(new([new(1, null), new(2, "ok")])).Issues
            is [{ Code: nameof(OnceRequiredAttribute), Message: "Label required" }],
            "Derived attributes retain display metadata and instance isolation");
        Console.WriteLine("Annotation parity: 40 rows x 2 languages");
    }

    public static async Task Run()
    {
        DataOnlyRows();
        AnnotationParity();
        await OriginalRows();
        var ja = CultureInfo.GetCultureInfo("ja-JP");
        var en = CultureInfo.GetCultureInfo("en-US");
        var model = new Shipment(new(10, 20), [new(7, 1, 0)], 0, null);
        var schema = Shipment.StructureSchema;
        ShipmentEditSession session = schema.BeginEdit(model);
        Require(typeof(DeliveryWindow).GetMethod("__SVValidate_Ordered", BindingFlags.NonPublic | BindingFlags.Static) != null,
            "Generate rules on reachable partial models automatically");
        Require(schema.BeginEdit(model, validation: false).Validation == null &&
            !schema.Editor().Begin(model).Validation!.IsValid, "Explicit opt-out and component-owned editor");
        var issue = schema.Validate(model).Issues.Single();
        Require(issue.GetMessage(ja) == "数量は1～999の範囲で指定してください。" &&
            issue.GetMessage(en) == "Quantity must be between 1 and 999.", "Format range and localized name");
        session.Fields.Window.Start.Set(30);
        var problem = session.Problems.First(p => p.Code == "InvalidRange");
        Require(problem.GetMessage(ja) == "終了は開始より後に指定してください" &&
            problem.GetMessage(en) == "End must follow start", "One diagnostic, two languages");
        var batch = BatchModel.StructureSchema.BeginEdit(new([new(7, -1), new(8, -2), new(9, 1)]));
        batch.EnableValidation();
        var batchRows = batch.Fields.Rows;
        batchRows.ByKey(8).Value.SetInput("-", _ => (false, 0));
        Require(batch.Validation!.Issues.Single().Targets.Single() == "$/Rows/7/Value",
            "Invalid input must not reuse the preceding row value");
        batchRows.ByKey(8).Value.Set(-3);
        batch.Refresh();
        Require(batch.Problems.Count == 2 && batch.Problems.Select(p => p.Target).Distinct().Count() == 2,
            "One column definition, two distinct row addresses");
        await CleanRows();
        await RuleParity();
        var original = new Shipment(new(10, 20), [new(7, 1m, 1), new(8, 2m, 1)], 0, null);
        var edit = Shipment.StructureSchema.BeginEdit(original);
        Require(edit.Validation!.IsValid, "Validation by default");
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
        x.Set(8);
        Require(!await probe.CommitConfirmedAsync(Save) && saves == 1 &&
            probe.Problems is [{ Target: "", Message: "Object error" }] &&
            probe.Validation!.Issues.Single().Paths.Single().Equals(StructurePath.Root),
            "Blank member names must fall back to an object-level error without saving");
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
        if (X == 6) yield return new("Unavailable", ["", nameof(X)]);
        if (X == 8) yield return new("Object error", ["", " "]);
    }
}


internal sealed class CheckCandidateAttribute : ValidationAttribute
{
    private bool used;
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (used) throw new Exception("Shared mutable validation attribute");
        used = true;
        if (validationContext.ObjectInstance is not Probe p || !Equals(p.X, value))
            throw new Exception("Wrong instance");
        return p.X == 7 ? new ValidationResult("Custom") : ValidationResult.Success;
    }
}

[GenerateStructureSchema("batch-probe"), GenerateStructureEdits]
internal sealed record BatchModel(System.Collections.Immutable.ImmutableArray<BatchRow> Rows);

#if REFLECTION_ROWS
internal sealed record BatchRow(
#else
internal sealed partial record BatchRow(
#endif
    [property: StructureSchemaKey] int Id, int Value)
{
    internal static int Checks;
    [StructureRule(nameof(Value))]
    private static bool Valid(int value) { Checks++; return value >= 0; }
}

[GenerateStructureSchema("limits"), GenerateStructureEdits, GenerateStructureValidation]
internal sealed partial record Limits(int Start, int End, int Count)
{
    internal static int IntervalCalls, CountCalls;

    [StructureRule(nameof(Start), nameof(End))]
    private static bool Ordered(int start, int end) { IntervalCalls++; return start < end; }

    [StructureRule(nameof(Count))]
    private static bool Positive(int count) { CountCalls++; return count > 0; }
}

[GenerateStructureSchema("rewrite-batch"), GenerateStructureEdits]
internal sealed record RewriteBatch(System.Collections.Immutable.ImmutableArray<BatchRow> Rows, bool Rewrite)
{
    [StructureFactory]
    public static RewriteBatch Build(RewriteBatch original, System.Collections.Immutable.ImmutableArray<BatchRow> rows,
        bool rewrite) => new(rewrite ? rows.SetItem(0, new(7, -1)) : rows, rewrite);
}

[GenerateStructureSchema("window-table"), GenerateStructureEdits]
internal sealed record WindowTable(System.Collections.Immutable.ImmutableArray<WindowRow> Rows);

[GenerateStructureValidation]
internal sealed partial record WindowRow([property: StructureSchemaKey] int Id, int Start, int End)
{
    [StructureRule(nameof(Start), nameof(End), Warning = true, Code = "Interval", ErrorMessage = "Order")]
    private static bool Ordered(int start, int end) => start < end;
}

[GenerateStructureSchema("ranged-table"), GenerateStructureEdits]
internal sealed record RangedTable(System.Collections.Immutable.ImmutableArray<RangedRow> Rows);

[GenerateStructureValidation]
internal sealed partial record RangedRow([property: StructureSchemaKey] int Id, [property: Range(1, 10)] int Value)
{
    [StructureRule(nameof(Value))]
    private static bool Valid(int value) => value >= 0;
}

[GenerateStructureSchema("annotated-table"), GenerateStructureEdits]
internal sealed record AnnotatedTable(System.Collections.Immutable.ImmutableArray<AnnotatedRow> Rows);

[GenerateStructureValidation]
internal sealed partial record AnnotatedRow([property: StructureSchemaKey] int Id,
    [property: Range(1, 99)] int Value,
    [property: Required, StringLength(5, MinimumLength = 2)] string? Name)
{
    [StructureRule(nameof(Value))]
    private static bool Valid(int value) { BatchRow.Checks++; return value != 42; }
}

[GenerateStructureSchema("bounds-table"), GenerateStructureEdits]
internal sealed record BoundsTable(System.Collections.Immutable.ImmutableArray<BoundsRow> Rows);

[GenerateStructureValidation]
internal sealed partial record BoundsRow([property: StructureSchemaKey] int Id,
    [property: Range(0.0, 1.0, MinimumIsExclusive = true, MaximumIsExclusive = true,
        ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.Bounds))]
    double? Ratio);

internal static class ValidationMessages
{
    public static string Bounds => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja"
        ? "0 より大きく 1 より小さい値を入力してください。" : "Enter a value strictly between 0 and 1.";
}

[GenerateStructureSchema("custom-table"), GenerateStructureEdits]
internal sealed record CustomTable(System.Collections.Immutable.ImmutableArray<CustomRow> Rows);

[GenerateStructureValidation]
internal sealed partial record CustomRow([property: StructureSchemaKey] int Id,
    [property: Display(Name = "Label"), OnceRequired(ErrorMessage = "{0} required")] string? Name);

internal sealed class OnceRequiredAttribute : RequiredAttribute
{
    private bool used;
    public override bool IsValid(object? value)
    {
        if (used) throw new Exception("Derived attribute shared between rows");
        used = true;
        return base.IsValid(value);
    }
}

[GenerateStructureSchema("plain-table"), GenerateStructureEdits]
internal sealed record PlainTable(System.Collections.Immutable.ImmutableArray<PlainRow> Rows)
{
    public static PlainTable Create(int count) =>
        new([.. Enumerable.Range(1, count).Select(i => new PlainRow(i, 1, "Box"))]);
}

internal sealed partial record PlainRow([property: StructureSchemaKey] int Id,
    [property: Range(1, 99)] int Value,
    [property: Required, StringLength(5)] string Name);

[GenerateStructureSchema("marked-table"), GenerateStructureEdits]
internal sealed record MarkedTable(System.Collections.Immutable.ImmutableArray<MarkedRow> Rows)
{
    public static MarkedTable Create(int count) =>
        new([.. Enumerable.Range(1, count).Select(i => new MarkedRow(i, 1, "Box"))]);
}

[GenerateStructureValidation]
internal sealed partial record MarkedRow([property: StructureSchemaKey] int Id,
    [property: Range(1, 99)] int Value,
    [property: Required, StringLength(5)] string Name);

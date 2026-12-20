using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using Immutive.StructuralView;
using Immutive.StructuralView.Editing;

internal static class KeyIdentity
{
    internal static async Task Check()
    {
        var first = new DateTime(2026, 12, 20, 12, 0, 0, 1);
        var second = first.AddTicks(1);
        var schema = DatedRun.StructureSchema;
        var invalid = new DatedRun([new(first, 0), new(second, 0)]);
        var snapshot = schema.Validate(invalid);
        var paths = snapshot.Issues.SelectMany(i => i.Paths).ToHashSet();
        if (paths.Count != 2 || snapshot.Issues.SelectMany(i => i.Targets).Distinct().Count() != 2 ||
            !paths.SetEquals(schema.Read(invalid).Values.Where(v => v.Path.LastSegment?.MemberId == "Amount")
                .Select(v => v.Path)))
            throw new Exception("Timestamp paths differ between reading and validation");
        var edit = schema.BeginEdit(invalid);
        if (edit.Problems.Select(p => p.Target).Distinct().Count() != 2 ||
            !paths.SetEquals(edit.Validation!.Issues.SelectMany(i => i.Paths)))
            throw new Exception("Each timestamp must identify a separate field");
        var rows = edit.Fields.Rows;
        rows.Move(first, 1);
        rows.ByKey(first).Amount.Set(1);
        if (edit.Problems.Count != 1 || !edit.Validation!.Issues.Single().Paths.Single()
            .Equals(StructurePath.Root.AppendMember("Rows").AppendKey(second).AppendMember("Amount")))
            throw new Exception("Editing one timestamp changed another row");
        if (await edit.CommitAsync((_, _) => throw new Exception("Saved invalid rows")))
            throw new Exception("Accepted an invalid timestamp row");
        rows.ByKey(second).Amount.Set(2);
        if (!await edit.CommitAsync((value, _) => Task.FromResult<DatedRun?>(value)))
            throw new Exception("Valid timestamp rows blocked");
    }
}

[GenerateStructureSchema("DatedRun"), GenerateStructureEdits]
internal sealed record DatedRun(ImmutableArray<DatedRow> Rows);
internal sealed record DatedRow([property: StructureSchemaKey] DateTime Id,
    [property: Range(1, 9)] int Amount);

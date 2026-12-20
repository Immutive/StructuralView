using Immutive.StructuralView;

namespace Workflows;

// A stocktake moved from a rectangular shelf plan to bins identified by code.
// 棚卸しの管理方法を、平面図の座標から棚コードに変更しました。
internal static class Audit
{
    private sealed record Sheet(Cell[,] Shelves);
    private sealed record Cell(int Units);
    private sealed record Inventory(Bin[] Bins, Dictionary<string, string> Labels);
    private sealed record Bin(string Code, int[] Boxes);

    public static string Run(int input)
    {
        var (definition, selection, original) = SaveSheet(input);
        var schema = DefineInventory();
        var before = new Inventory([new("A", [3]), new("B", [input, 1])],
            new(StringComparer.Ordinal) { ["B"] = "Blue" });
        var after = new Inventory([new("b", [input, 3]), new("C", [9])],
            new(StringComparer.OrdinalIgnoreCase) { ["B"] = "Blue" });

        var restored = Migrate(definition, selection, schema);
        var count = restored.Compare(before, after);
        var start = count.Before.Values.Single();
        var end = count.After.Values.Single();
        if (start.Node is null || end.Node is null || start.ValueType != original.ValueType ||
            !Equals(start.Value, original.Value) || !Equals(end.Value, input + 3) ||
            count.Changes.Single().Kind != StructureChangeKind.Modified)
            throw new InvalidOperationException("The migrated count must agree with the sheet before any edits.");

        string details = TraceChanges(schema, before, after, start.Node, end.Node);
        return $"{original.Path} → {end.Path} = {start.Value} → {end.Value} pieces\n{details}";
    }

    private static (StructureDefinitionSnapshot, StructureSelectionParts, StructureValue) SaveSheet(int input)
    {
        var cell = StructureSchema.Define<Cell>("cell", b =>
            b.Scalar("Units", c => c.Units, contract: new("piece", "count/v1", "integer/v1", "on-hand")));
        var schema = StructureSchema.Define("inventory", (StructureBuilder<Sheet> b) =>
            b.Grid<Cell[,], Cell>("Shelves", s => s.Shelves, cell), out var shelves);
        var units = cell.GetField<int>("Units");
        schema = schema.WithFieldId(shelves.Cells.All().Get(units), "units");
        var selected = schema.Select(shelves.Cells.ByCoordinate(0, 1).Get(units));
        var sheet = new Sheet(new Cell[,] { { new(3), new(input + 1) } });
        var snapshot = StructureDefinitionSnapshot.FromJson(schema.ExportStructure(TypeId).ToJson());
        return (snapshot, selected.ExportSelection(), selected.Read(sheet).Values.Single());
    }

    private static StructureSchema<Inventory> DefineInventory()
    {
        var bin = StructureSchema.Define<Bin>("bin", b =>
        {
            b.RepeatValues<int[], int>("Boxes", x => x.Boxes);
            b.Scalar("Units", x => x.Boxes.Sum(), contract: new("piece", "sum/v2", "integer/v1", "on-hand"));
        });
        var schema = StructureSchema.Define("inventory", (StructureBuilder<Inventory> b) =>
        {
            var rows = b.Repeat("Bins", x => x.Bins, x => x.Code, bin, StringComparer.OrdinalIgnoreCase, "bin-code/v1");
            b.DictionaryValues<Dictionary<string, string>, string, string>("Labels", x => x.Labels);
            return rows;
        }, out var bins);
        return schema.WithFieldId(bins.All().Get(bin.GetField<int>("Units")), "units");
    }

    private static string TypeId(Type type) =>
        type == typeof(int) ? "int" :
        type == typeof(string) ? "text" :
        typeof(IReadOnlyList<int>).IsAssignableFrom(type) ? "coordinate" :
        typeof(IReadOnlyList<(int LowerBound, int Length)>).IsAssignableFrom(type) ? "shape" :
        throw new NotSupportedException(type.Name);

    private static StructureSchema<Inventory> Migrate(StructureDefinitionSnapshot previous,
        StructureSelectionParts saved, StructureSchema<Inventory> current)
    {
        // The field ID survived, but a coordinate cannot be used as a bin code.
        // 在庫数の項目 ID は同じでも、座標を棚コードには使えません。
        var field = saved.Fields.Single();
        var source = field.Elements.Single();
        CheckRejection(current, saved, field);
        var next = current.ExportStructure(TypeId);
        if (previous.SchemaId != next.SchemaId || previous.Version != next.Version)
            throw new InvalidDataException("Check the inventory definition and format version.");

        var differences = previous.Compare(next);
        var grid = differences.Single(d => d.SchemaId == source.SchemaId && d.FieldId == source.FieldId);
        var move = differences.Single(d => d.SchemaId == field.SchemaId && d.FieldId == field.FieldId);
        var bins = current.GetFields().Single(f => f.MemberId == nameof(Inventory.Bins));
        var target = differences.Single(d => d.SchemaId == bins.SchemaId && d.FieldId == bins.Id);
        if (source is not { Kind: StructureSelectionKind.ByKey, Repetition: StructureRepeatKind.Map, Index: null } ||
            grid.Before is not { Kind: StructureFieldKind.Repeated, Repetition: StructureRepeatKind.Map,
                ArrayRank: 2, KeyTypeId: "coordinate" } ||
            target.After is not { Repetition: StructureRepeatKind.KeyedSequence, KeyTypeId: "text",
                KeyPolicyId: "bin-code/v1" } || bins.KeyType != typeof(string) || bins.ElementType != typeof(Bin))
            throw new InvalidDataException("Expected a two-dimensional shelf plan and bins keyed by code.");

        CheckCount(move, current.GetDescendants(bins).Single(f =>
            f.SchemaId == field.SchemaId && f.Id == field.FieldId));

        // This warehouse's conversion table applies only to these two original cells.
        // この倉庫で対応が確認できているのは、元の 2 区画だけです。
        string code = source.Key switch
        {
            { CodecId: "array-coordinate", Version: 1, Payload: "0,0" } => "A",
            { CodecId: "array-coordinate", Version: 1, Payload: "0,1" } => "B",
            _ => throw new InvalidDataException($"Unknown shelf in {field.SchemaId}/{field.FieldId}.")
        };
        var byCode = source with
        {
            SchemaId = bins.SchemaId, FieldId = bins.Id, Repetition = bins.Repetition!.Value,
            KeyPolicyId = target.After.KeyPolicyId,
            Key = source.Key with { CodecId = "string", Version = 1, Payload = code }
        };
        return current.RestoreSelectionParts(new(saved.Version, saved.SchemaId,
            [new(field.SchemaId, field.FieldId, [byCode])]));
    }

    private static void CheckRejection(StructureSchema<Inventory> current, StructureSelectionParts saved,
        StructureSelectionField field)
    {
        try { current.RestoreSelectionParts(saved); }
        catch (StructureSelectionRestoreException failure)
        {
            var issue = failure.Errors.Single();
            if (issue.SelectionIndex != 0 || issue.SchemaId != field.SchemaId || issue.FieldId != field.FieldId)
                throw new InvalidDataException(issue.Message, failure);
            return;
        }
        throw new InvalidOperationException("A shelf coordinate must not restore directly as a bin code.");
    }

    private static void CheckCount(StructureDefinitionDifference move, StructureFieldInfo units)
    {
        // Approve the new sum only for the same business quantity, unit and comparison rule.
        // 棚内の合計に切り替えるのは、業務上の意味、単位、比較規則が変わらない場合だけです。
        if (move.Kind != StructureDefinitionChangeKind.Modified ||
            move.Before is not { Kind: StructureFieldKind.Scalar, ValueTypeId: "int" } old ||
            move.After is not { Kind: StructureFieldKind.Scalar, ValueTypeId: "int" } revised ||
            old.ParentSchemaId != revised.ParentSchemaId || old.ParentId == revised.ParentId ||
            units.IsMapKey || !units.IsNumeric || units.BasicType != typeof(int) || units.ValueType != typeof(int))
            throw new InvalidDataException("Expected an integer count under a new parent.");

        var original = new StructureFieldContract(old.UnitId, old.CalculationId, old.ComparisonId, old.MeaningId);
        var contract = units.Contract;
        if (original != new StructureFieldContract("piece", "count/v1", "integer/v1", "on-hand") ||
            contract is null || contract.UnitId != original.UnitId || contract.MeaningId != original.MeaningId ||
            contract.ComparisonId != original.ComparisonId || contract.CalculationId != "sum/v2")
            throw new InvalidDataException("The count no longer matches the approved conversion.");
    }

    private static string TraceChanges(StructureSchema<Inventory> schema, Inventory before, Inventory after,
        StructureNode start, StructureNode end)
    {
        // Audit the whole inventory separately so the selected total can be explained by its boxes.
        // 在庫全体の差分も別に調べ、選択した合計の増減を箱ごとに説明します。
        var log = new StockChanges();
        schema.VisitChanges(before, after, log);
        var removed = log.Structure.Single(c => c.Kind == StructureChangeKind.Removed);
        var added = log.Structure.Single(c => c.Kind == StructureChangeKind.Added);
        var labels = log.Structure.Single(c => c.PolicyChanges != StructureCollectionPolicyChange.None);
        if (removed.BeforeIndex != 0 || added.AfterIndex != 1 ||
            labels.PolicyChanges != StructureCollectionPolicyChange.KeyEquality)
            throw new InvalidOperationException("Check the bin positions and the label matching policy.");

        var inventory = schema.Read(after);
        // Reuse the original key segment so “B” and “b” still match under the bin policy.
        // 元のキー要素を使い、棚コードの照合規則に従って B と b を対応付けます。
        var bins = inventory.Root.EnumerateNodes().First(n => n.GroupKind == StructureGroupKind.KeyedSequence);
        var key = start.Path.LeafFirst().First(s => s.Kind == StructurePathSegmentKind.Key);
        var bin = bins.Path.Append(key);
        // An object-keyed cache must find the same bin even when the key spelling differs.
        // 大文字・小文字が異なっても、object をキーにするキャッシュで同じ棚を見つけられることを確認する。
        object? cached = end.Path.Parent;
        if (!bin.Equals(cached) || bin.GetHashCode() != cached!.GetHashCode())
            throw new InvalidOperationException("Equivalent paths must work as cache keys.");
        var changed = log.Boxes.Single(edit => edit.Path.StartsWith(bin));
        var box = StructurePath.Root.AppendMember(nameof(Bin.Boxes)).AppendIndex(changed.Path[^1].Index!.Value);
        if (bins.KeyType != key.KeyType || !bin.Equals(end.Path.Parent) || !bin.Concat(box).Equals(changed.Path) ||
            !inventory.TryGetNode(bin, out var row) || !row.TryGetNode(box, out var quantity) ||
            quantity.ValueType != end.ValueType || quantity.Value is not int units ||
            units - changed.Before != (int)end.Value! - (int)start.Value!)
            throw new InvalidOperationException("The changed box must explain the difference in the total.");

        var scope = labels.Path.IsRoot ? "inventory" : labels.Path.ToString();
        return $"{quantity.Path} = {changed.Before} → {units} · {scope} {labels.PolicyChanges}\n" +
            $"Removed {removed.Path} at [{removed.BeforeIndex}] · added {added.Path} at [{added.AfterIndex}]";
    }

    private sealed class StockChanges : IStructureChangeVisitor
    {
        internal readonly List<StructureChange> Structure = [];
        internal readonly List<(StructurePath Path, int Before)> Boxes = [];

        public bool Modified<T>(in StructureVisitPath path, T before, T after)
        {
            // Retain each changed box's position and old count. Skip the sum to avoid double counting.
            // 箱の位置と変更前の数量を保存します。二重計上を避けるため、合計は除きます。
            if (path.LastSegment?.Kind == StructurePathSegmentKind.Index && before is int units)
                Boxes.Add((path.ToPath(), units));
            return true;
        }

        public bool Structural(StructureChange change)
        {
            Structure.Add(change);
            return true;
        }
    }
}

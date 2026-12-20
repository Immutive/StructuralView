using Immutive.StructuralView;

namespace Workflows;

// A saved price column points through a category to one product in a recursive catalog.
// 再帰する商品カタログで、分類をたどって商品の価格を表示する設定を移行します。
internal static class Catalog
{
    private const string CodePolicy = "product-code/v1";
    private sealed record Product(string Code, int Price, IReadOnlyList<Product> Children);

    public static string Run(int input)
    {
        var drill = new Product("DRILL", 100, []);
        var saw = new Product("SAW", 150, []);
        var tools = new Product("TOOLS", 0, [drill, saw]);
        var garden = new Product("GARDEN", 0, []);
        var original = new Product("SHOP", 0, [garden, tools]);
        var revised = original with
        {
            Children = [tools with { Children = [saw, drill with { Code = "DR-10", Price = input }] }, garden]
        };

        var old = Define(false, out var children);
        var product = children.ByIndex(1).Repeat(children).ByIndex(0);
        var columns = old.Select(old.GetField<string>("Code"), product.Get(old.GetField<int>("Price")));
        var saved = columns.ExportSelection();
        var current = Define(true, out _);

        // The new schema rejects positional settings. Keep the original column number in the message.
        // 新しい定義では位置指定を復元できません。元の列番号を利用者に伝えます。
        var problem = Explain(current, saved);
        var column = problem.SelectionIndex!.Value;
        var price = columns.Read(original).Values.Single(v => v.SelectionIndex == column);
        var field = saved.Fields[column];
        var steps = FindCodes(old.Read(original), price.Path, field);

        StructureSchema<Product> Rebuild()
        {
            var fields = saved.Fields.ToArray();
            fields[column] = new(field.SchemaId, field.FieldId, steps);
            return current.RestoreSelectionParts(new(saved.Version, saved.SchemaId, fields));
        }

        // A valid key can be missing in the new catalog. Use the approved replacement for this product.
        // キーの形式が正しくても、新しい商品一覧に存在するとは限りません。確認済みの後継コードを適用します。
        var pending = Rebuild().Read(revised).Values.Single(v => v.SelectionIndex == column);
        var key = steps[^1].Key!;
        if (pending.Status != StructureValueStatus.Missing || key.Payload != "DRILL")
            throw new InvalidOperationException("Expected the retired drill code.");
        var missing = new StructureSelectionError(column, field.SchemaId, field.FieldId,
            $"Missing code {key.Payload}");
        // Send the supplier only the retired SKU. Keep the internal location for the settings editor.
        // 仕入先には廃番のコードだけを伝え、設定画面用の位置と内部 ID は渡さない。
        var notice = missing with { SelectionIndex = null, SchemaId = null, FieldId = null };
        if (notice is not { SelectionIndex: null, SchemaId: null, FieldId: null } || missing.SelectionIndex != column)
            throw new InvalidOperationException("Keep the two audiences separate.");
        steps[^1] = steps[^1] with { Key = key with { Payload = "DR-10" } };

        // Check the replacement in the revised catalog before saving the corrected setting.
        // 後継商品を新しい一覧で確認してから、修正した設定を保存します。
        var corrected = Rebuild();
        var match = corrected.Read(revised).Values.Single(v => v.SelectionIndex == column);
        if (match.Status != StructureValueStatus.Present || match.Path[^2].Key is not "DR-10")
            throw new InvalidDataException("The replacement drill is missing.");

        var json = corrected.SaveSelection();
        var restored = current.RestoreSelection(json).Read(revised).Values.ToArray();
        if (restored is not [{ Value: "SHOP" }, { Path: [_, { Key: "TOOLS" }, _, { Key: "DR-10" }, _],
            Value: int amount }] || amount != input)
            throw new InvalidOperationException("Expected the selected price after both lists were reordered.");

        return $"#{missing.SelectionIndex + 1} {problem.Message}\n{notice.Message} → DR-10\n" +
            $"{restored[column].Path} = {price.Value} → {amount}";
    }

    private static StructureSchema<Product> Define(bool byCode, out StructureRepeat<Product, Product> children)
    {
        return StructureSchema.Define("catalog", (StructureBuilder<Product> b) =>
        {
            b.Scalar("Code", p => p.Code);
            b.Scalar("Price", p => p.Price);
            return byCode
                ? b.RepeatSelf("Children", p => p.Children, p => p.Code, StringComparer.Ordinal, CodePolicy)
                : b.RepeatSelf("Children", p => p.Children);
        }, out children);
    }

    private static StructureSelectionError Explain(StructureSchema<Product> current, StructureSelectionParts saved)
    {
        try { current.RestoreSelectionParts(saved); }
        catch (StructureSelectionRestoreException failure)
        {
            var error = failure.Errors.Single();
            if (error.SelectionIndex is not int i ||
                saved.Fields[i].Elements is not [{ Kind: StructureSelectionKind.ByIndex },
                    { Kind: StructureSelectionKind.ByIndex }])
                throw;
            return error with { Message = "Select the category and product by code." };
        }
        throw new InvalidOperationException("The original selection should require migration.");
    }

    private static StructureSelectionElement[] FindCodes(StructureTree original, StructurePath path,
        StructureSelectionField field)
    {
        // Resolve every position against the snapshot that was used to save the column.
        // 保存時と同じスナップショットを使い、各階層で元の位置にあったコードを調べます。
        var prefix = new List<StructurePathSegment>();
        var result = new List<StructureSelectionElement>();
        foreach (var part in path)
        {
            prefix.Add(part);
            if (part.Kind != StructurePathSegmentKind.Index) continue;
            var codePath = StructurePath.Create(prefix).AppendMember(nameof(Product.Code));
            var old = field.Elements[result.Count];
            if (old.Index != part.Index || !original.TryGetNode(codePath, out var node) || node.Value is not string code)
                throw new InvalidDataException($"Cannot identify the product at {codePath}.");
            result.Add(old with
            {
                Kind = StructureSelectionKind.ByKey, Index = null, Key = new("string", 1, code),
                Repetition = StructureRepeatKind.KeyedSequence, KeyPolicyId = CodePolicy
            });
        }
        if (result.Count != field.Elements.Count)
            throw new InvalidDataException("The saved selection no longer has a complete path.");
        return result.ToArray();
    }
}

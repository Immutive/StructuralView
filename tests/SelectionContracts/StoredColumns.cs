using Immutive.StructuralView;
using OrderExample;

// 注文画面の DB では、明細の指定を 1 行ずつ保存する。明細キーの列は整数。
internal static class StoredColumns
{
    private sealed record Setting(string SchemaId, string RepeatId, string FieldSchemaId, string FieldId, int LineId);

    internal static void Check()
    {
        int reads = 0;
        var line = StructureSchema.Define<Line>("line", b =>
            b.Scalar("Quantity", x => x.Quantity, label: _ => "明細値"));
        StructureSchema<Order> Define(string policy)
        {
            var orders = StructureSchema.Define<Order>("orders", b =>
                b.Repeat("Lines", x => { reads++; return x.Lines; }, x => x.Id, line, policyId: policy));
            return orders.Extend(orders.GetRepeat<Line>("Lines"), "pricing", b =>
                b.Scalar("Price", x => x.UnitPrice, label: _ => "明細値", contract: new(unitId: "JPY")));
        }

        var current = Define("line/v1");
        var scope = current.GetFields().Single(f => f.MemberId == "Lines");
        var element = current.GetFields(scope).Single();
        var fields = current.GetFields(element).ToDictionary(f => (f.SchemaId, f.Id));
        var menu = fields.Values.ToDictionary(f => f.MemberId!);
        var lines = current.GetRepeat<Line>("Lines");
        Setting Choose(StructureFieldInfo field, int id) => new(scope.SchemaId, scope.Id, field.SchemaId, field.Id, id);

        StructureFieldInfo Resolve(Setting saved)
        {
            if (saved.SchemaId != scope.SchemaId || saved.RepeatId != scope.Id ||
                !fields.TryGetValue((saved.FieldSchemaId, saved.FieldId), out var field))
                throw new InvalidDataException("明細と項目を選び直してください。");
            return field;
        }

        // この画面で扱える型と階層は既知。どの明細のどの項目を読むかは実行時に決まる。
        StructureSelection<Order> Bind(Setting saved)
        {
            var field = Resolve(saved);
            var row = lines.ByKey(saved.LineId);
            if (field.ValueType == typeof(decimal)) return row.Get(lines.Element.GetField<decimal>(field.MemberId!));
            if (field.ValueType == typeof(int)) return row.Get(lines.Element.GetField<int>(field.MemberId!));
            throw new InvalidDataException("この画面では扱えない型です。");
        }

        StructureSchema<Order> Open(string definition, params Setting[] settings)
        {
            // この画面は定義に変更があれば再確認する。保存した選択の JSON は必要ない。
            var previous = StructureDefinitionSnapshot.FromJson(definition);
            if (previous.Compare(current.ExportStructure(t => t.Name)).Count != 0)
                throw new InvalidDataException("保存した定義と現在の定義が異なります。");
            return current.Select(settings.Select(Bind).ToArray());
        }

        string Definition(string policy) => Define(policy).ExportStructure(t => t.Name).ToJson();
        var saved = Definition("line/v1");
        var price = Choose(menu["Price"], 7);
        var quantity = Choose(menu["Quantity"], 7);
        var retired = price with { FieldId = "retired", LineId = 9 };
        Reject(() => Open(saved, retired, quantity));
        Reject(() => Open(saved, price with { RepeatId = "old-lines" }));
        Reject(() => Open(saved, quantity with { SchemaId = "other" }));
        Reject(() => Open(saved, price with { FieldSchemaId = scope.SchemaId }));
        Reject(() => Open(Definition("line/v2"), price));

        // 利用者が項目とキーを訂正。元の列名や表示名から移動先を推定しない。
        var corrected = retired with { FieldId = menu["Price"].Id, LineId = 7 };
        Setting[] requests = [corrected, price with { LineId = 9 }, quantity, quantity with { LineId = 9 }];
        var selected = Open(saved, requests);
        if (reads != 0) throw new InvalidOperationException("設定の点検中に注文を読みました。");

        // この画面では ByKey で 1 指定につき 1 件だけ返る。欠損の位置は複数の指定で重なるので除く。
        var comparison = selected.Compare(OrderCase.Before(), OrderCase.After());
        var values = comparison.After.Values.ToArray();
        if (values.Length != requests.Length) throw new InvalidOperationException("指定と取得件数が一致しません。");
        var origins = requests.Zip(values, (setting, value) => (setting, value))
            .Where(pair => pair.value.Status == StructureValueStatus.Present)
            .ToDictionary(pair => pair.value.Path, pair => (Resolve(pair.setting), pair.setting.LineId));
        var rows = comparison.ForDisplay(new()).After.Values.ToArray();
        var changes = comparison.Changes.ToDictionary(c => origins[c.Path]);
        var unitPrice = (menu["Price"], 7);
        var count = (menu["Quantity"], 7);
        if (rows.Length != 2 || rows[0].Name != rows[1].Name ||
            !rows.Select(r => origins[r.GetSourcePath()]).ToHashSet().SetEquals([unitPrice, count]) ||
            changes[unitPrice] is not { Before.Value: 100m, After.Value: 50m } ||
            changes[count] is not { Before.Value: 1, After.Value: 2 } || reads != 2)
            throw new InvalidOperationException("同じ名前の表示行と変更から明細キーと項目定義を取得できません。");
    }

    private static void Reject(Action open)
    {
        try { open(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("不整合のある設定を受け付けました。");
    }
}

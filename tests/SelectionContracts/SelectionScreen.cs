using Immutive.StructuralView;
using OrderExample;

// アプリの設定画面で選択を一つずつ保存し、注文を取得する前に点検する例。
internal static class SelectionScreen
{
    private sealed record Setting(string Name, string SchemaId, string FieldId, string Json);

    private static List<(int Position, string Name, string Reason)> FindProblems(
        Setting[] settings, StructureDefinitionSnapshot saved, StructureSchema<Order> current)
    {
        var changes = saved.Compare(current.ExportStructure(t => t.Name))
            .ToDictionary(d => (d.SchemaId, d.FieldId));
        var problems = new List<(int, string, string)>();
        foreach (var (index, setting) in settings.Index())
        {
            try { current.RestoreSelection(setting.Json); }
            catch (ArgumentException)
            {
                // 例外の文面は解析しない。定義の変更から確認できた事実だけを表示する。
                var change = changes.GetValueOrDefault((setting.SchemaId, setting.FieldId));
                var reason = change switch
                {
                    { Kind: StructureDefinitionChangeKind.Removed, Before.ParentId: not null } => "以前の親に項目がない",
                    { Kind: StructureDefinitionChangeKind.Removed } => "以前の項目 ID がない",
                    { Before: { } old, After: { } now } when old.KeyPolicyId != now.KeyPolicyId => "照合規則 ID が変更された",
                    _ => "保存した指定を確認"
                };
                problems.Add((index + 1, setting.Name, reason));
            }
        }
        return problems;
    }

    internal static void CheckSavedRows()
    {
        int reads = 0;
        T Count<T>(T value) { reads++; return value; }
        var shipping = StructureSchema.Define<ShippingOptions>("shipping", b => b.Scalar("Fee", x => Count(x.Cost)));
        var line = StructureSchema.Define<Line>("line", b => b.Scalar("Price", x => Count(x.UnitPrice)));
        StructureSchema<Order> Define(bool updated) => StructureSchema.Define<Order>("orders", b =>
        {
            b.Scalar("Count", x => Count(x.Lines.Count));
            b.Scalar(updated ? "Amount" : "Total", x => Count(x.Lines.Sum(l => l.Subtotal)));
            if (updated) b.Scalar("Fee", x => Count(x.Shipping.Cost));
            else b.Group("Shipping", x => Count(x.Shipping), shipping);
            b.Repeat("Lines", x => Count(x.Lines), x => Count(x.Id), line, policyId: updated ? "id/v2" : "id/v1");
        });

        var original = Define(false);
        var snapshot = StructureDefinitionSnapshot.FromJson(original.ExportStructure(t => t.Name).ToJson());
        // 指定ごとに、照合したい項目または親の一覧の ID を選択とともに残す。
        Setting Save(string name, StructureFieldInfo field, StructureSelection<Order> selection) =>
            new(name, field.SchemaId, field.Id, original.Select(selection).SaveSelection());
        var lines = original.GetRepeat<Line>("Lines");
        var price = lines.ByKey(7).Get(line.GetField<decimal>("Price"));
        var count = original.GetField<int>("Count");
        var fee = original.GetField<decimal>("Shipping", "Fee");
        var total = original.GetField<decimal>("Total");
        Setting[] settings =
        [
            Save("単価", original.GetFields().Single(f => f.MemberId == "Lines"), price),
            Save("明細数", count.Info, count),
            Save("送料", fee.Info, fee),
            Save("金額", total.Info, total)
        ];

        if (FindProblems(settings, snapshot, original).Count != 0)
            throw new InvalidOperationException("保存した直後の選択を復元できません。");
        var current = Define(true);
        if (!FindProblems(settings, snapshot, current).SequenceEqual([
            (1, "単価", "照合規則 ID が変更された"), (3, "送料", "以前の親に項目がない"), (4, "金額", "以前の項目 ID がない")]))
            throw new InvalidOperationException("復元できない指定を画面の順に特定できません。");
        if (FindProblems([settings[1] with { Json = "{}" }], snapshot, current).Single().Reason != "保存した指定を確認")
            throw new InvalidOperationException("設定の破損をスキーマの変更と誤認しました。");
        if (reads != 0) throw new InvalidOperationException("設定の点検中に入力を取得しました。");
    }

    private sealed record Shipment(int Id, IReadOnlyList<Line> Lines);

    internal static void CheckOrigins()
    {
        var line = StructureSchema.Define<Line>("line", b =>
        {
            b.Scalar("Price", x => x.UnitPrice);
            b.Scalar("Quantity", x => x.Quantity);
            b.Scalar("Subtotal", x => x.Subtotal);
        });
        var shipment = StructureSchema.Define<Shipment>("shipment", b =>
            b.Repeat("Lines", x => x.Lines, x => x.Id, line));
        int reads = 0;
        var schema = StructureSchema.Define<Shipment[]>("daily", b =>
            b.Repeat("Shipments", x => { reads++; return x; }, x => x.Id, shipment));
        var shipments = schema.GetRepeat<Shipment>("Shipments");
        var lines = shipment.GetRepeat<Line>("Lines");
        var shipment1 = shipments.ByKey(1).Repeat(lines);
        var all = shipments.All().Repeat(lines);
        var price = line.GetField<decimal>("Price");
        var subtotal = line.GetField<decimal>("Subtotal");
        var expensive = all.Where(price, p => p >= 100m).Get(subtotal);
        StructureSelection<Shipment[]>[] requests =
        [
            shipment1.ByKey(10).Get(price),
            shipment1.All().Get(line.GetField<int>("Quantity")),
            shipment1.ByKey(9).Get(price),
            expensive
        ];

        Shipment[] empty = [new(1, [])];
        Shipment[] single = [new(1, [new(7, 100m, 2)])];
        Shipment[] before = [new(1, [new(7, 100m, 2), new(8, 150m, 3)]), new(2, [])];
        Shipment[] after = [new(2, []), new(1, [new(8, 150m, 3), new(7, 50m, 2)])];

        // 4 指定の結果は 6 件。2 件の欠損が示す位置は同じ明細一覧まで。
        var selected = schema.Select(requests);
        var values = selected.Read(before).Values.ToArray();
        if (reads != 1 || values is not [
            { Status: StructureValueStatus.Missing, Path: [_, { Key: 1 }, { MemberId: "Lines" }] },
            { Value: 2 }, { Value: 3 }, { Status: StructureValueStatus.Missing }, { Value: 200m }, { Value: 450m }]
            || !values[0].Path.Equals(values[3].Path)
            || !values.Select(v => v.SelectionIndex).SequenceEqual([0, 1, 1, 2, 3, 3]))
            throw new InvalidOperationException("指定順の取得結果または欠損の位置が異なります。");

        // 指定ごとに結果を束ねると、空の結果にも指定位置が残る。読み取りは独立する。
        var columns = requests.Select(r => schema.Select(r)).ToArray();
        StructureValue[][] ReadColumns(Shipment[] input) => columns.Select(c => c.Read(input).Values.ToArray()).ToArray();
        reads = 0;
        var grouped = ReadColumns(before);
        if (reads != 4 || grouped is not [
            [{ Status: StructureValueStatus.Missing }], [{ Value: 2 }, { Value: 3 }],
            [{ Status: StructureValueStatus.Missing }], [{ Value: 200m }, { Value: 450m }]]
            || ReadColumns(empty) is not [[_], [], [_], []]
            || ReadColumns(single) is not [[_], [_], [_], [_]]
            || ReadColumns(after)[3] is not [{ Path: [_, { Key: 1 }, _, { Key: 8 }, _], Value: 450m }])
            throw new InvalidOperationException("可変件数の結果を指定ごとに区別できません。");

        // 比較では片側で条件に合致すれば両側の元値を比較する。
        var comparison = columns[3].Compare(before, after);
        var change = comparison.Changes.Single(x => x.Kind == StructureChangeKind.Modified);
        if (change is not { Path: [_, { Key: 1 }, _, { Key: 7 }, { MemberId: "Subtotal" }],
            Before.Value: 200m, After.Value: 100m })
            throw new InvalidOperationException("並べ替え後の明細 7 の小計を追跡できません。");

        // 同じ値を指す指定は、個別に復元できても一括の選択では重複する。
        var onePrice = shipment1.ByKey(7).Get(price);
        var allPrices = all.All().Get(price);
        foreach (var request in new[] { onePrice, allPrices })
            schema.RestoreSelection(schema.Select(request).SaveSelection());
        try { schema.Select(onePrice, allPrices); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("重複する明細 7 の単価を受け付けました。");
    }
}

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using OrderExample;
using Immutive.StructuralView;

CheckOrders();
CheckSchemaAttributes();
CheckSavedFields();
CheckRuleMigration();
CheckRequestedRows();
CheckSelectionFeedback();
SelectionScreen.CheckSavedRows();
SelectionScreen.CheckOrigins();
CheckScopes();
CheckPredicate();
CheckPredicateOwner();
CheckStates();
CheckCaching();
CheckPriceSharing();
Console.WriteLine("項目の選択・取得・比較を確認しました。");

static void CheckOrders()
{
    var row = ObservedOrder.StructureFields.Lines.ByKey(7);
    var generated = ObservedOrder.StructureSchema.Select(ObservedOrder.StructureFields.Shipping.Cost, row.UnitPrice, row.Subtotal);

    foreach (var selected in new[] { generated, Select(StructureSchema.From<ObservedOrder>("order")), Select(ObservedOrder.Define()) })
    {
        var before = new ObservedOrder(OrderCase.Before());
        var after = new ObservedOrder(Reordered());
        var comparison = selected.Compare(before, after);
        Check(before.Shipping.CostReads == 0 && after.Shipping.CostReads == 0);
        Check(before.Lines.Concat(after.Lines).All(x => x is { KeyReads: 0, PriceReads: 0, SubtotalReads: 0 }));

        // ツリー、値一覧、差分のいずれが先に読まれても、同じ値を返す。
        Concurrent(i =>
        {
            if (i % 3 == 0) _ = comparison.Before.Root.Children.SelectMany(x => x.Children).ToArray();
            if (i % 3 == 1) _ = comparison.After.Values.First();
            Check(comparison.HasChanges);
            var changes = comparison.Changes.ToArray();
            Check(changes.Length == 2 && changes.All(c => c.Kind == StructureChangeKind.Modified));
            var fee = changes.Single(c => c.Path is [{ MemberId: "Shipping" }, { MemberId: "Cost" }]);
            Check(fee is { Before.Value: 1200m, After.Value: 1500.5m });
            var price = changes.Single(c => c.Path is [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "UnitPrice" }]);
            Check(price is { Before.Value: 100m, After.Value: 50m });
            Check(price.Path.Equals(price.Before!.Path) && price.Path.Equals(price.After!.Path));
            Check(comparison.Before.Values.Select(x => x.Value).SequenceEqual([1200m, 100m, 100m]));
            Check(comparison.After.Values.Select(x => x.Value).SequenceEqual([1500.5m, 50m, 100m]));
            Check(comparison.Changes.SequenceEqual(changes));
        });

        Check(before.Shipping.CostReads == 1 && after.Shipping.CostReads == 1);
        Check(before.Lines.Concat(after.Lines).All(x => x.KeyReads == 1));
        Check(before.Lines[0] is { PriceReads: 1, SubtotalReads: 1 } && after.Lines[1] is { PriceReads: 1, SubtotalReads: 1 });
        Check(before.Lines[1] is { PriceReads: 0, SubtotalReads: 0 } && after.Lines[0] is { PriceReads: 0, SubtotalReads: 0 });
    }

    static StructureSchema<ObservedOrder> Select(StructureSchema<ObservedOrder> schema)
    {
        var lines = schema.GetRepeat<ObservedLine>("Lines");
        var row = lines.ByKey(7);
        return schema.Select(schema.GetField<decimal>("Shipping", "Cost"),
            row.Get(lines.Element.GetField<decimal>("UnitPrice")), row.Get(lines.Element.GetField<decimal>("Subtotal")));
    }
}

static Order Reordered()
{
    var after = OrderCase.After();
    return after with { Lines = after.Lines.Reverse().ToArray() };
}

static string Fixture(string name) =>
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.json")).TrimEnd();

static void CheckSchemaAttributes()
{
    // 4a9288b で作った定義と選択。テスト対象のコードで期待値を再生成しない。
    var expected = Fixture("order-selection");
    var definition = StructureDefinitionSnapshot.FromJson(Fixture("order-definition"));
    var before = new StoredOrder([new(7, 100m, 60m), new(8, 200m, 140m)]);
    var after = new StoredOrder([new(8, 900m, 600m), new(7, 50m, 30m)]);
    var generated = StoredOrder.StructureSchema;
    Check(generated.Select(StoredOrder.StructureFields.Lines.ByKey(7).UnitPrice).SaveSelection() == expected);

    foreach (var schema in new[] { generated, StructureSchema.From<StoredOrder>("orders") })
    {
        var price = schema.GetDescendants().Single(field => field.MemberId == "price");
        Check(price.SchemaId == "orders" && price.Id == "auto:m:Lines/e/m:price");
        Check(price.GetDisplayName(System.Globalization.CultureInfo.GetCultureInfo("ja-JP")) == "単価");
        Check(!schema.GetDescendants().Any(field => field.MemberId == nameof(StoredLine.InternalCost)));
        Check(definition.Compare(schema.ExportStructure(type => type.Name)).Count == 0);
        var selected = schema.RestoreSelection(expected);
        Check(selected.SaveSelection() == expected);
        var change = selected.Compare(before, after).Changes.Single();
        Check(change is { Kind: StructureChangeKind.Modified, Before.Value: 100m, After.Value: 50m,
            Path: [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "price" }] });
        Check(schema.Read(before).Values.Count() == 4);
    }
}

static void CheckSavedFields()
{
    // 保存済み選択の解決と、型を含めた定義の検査を分ける。
    int reads = 0;
    var original = StructureSchema.Define<Line>("line", b =>
    {
        b.Scalar("units", x => { reads++; return x.Quantity; });
        b.Scalar("amount", x => { reads++; return x.Subtotal; });
    });
    var units = original.GetField<int>("units");
    var amount = original.GetField<decimal>("amount");
    var saved = original.Select(units).SaveSelection();
    var both = original.Select(units, amount).SaveSelection();
    var snapshot = StructureDefinitionSnapshot.FromJson(original.ExportStructure(t => t.Name).ToJson());
    var renamed = StructureSchema.Define<RenamedLine>("line", b =>
    {
        b.Scalar("units", x => { reads++; return x.Count; });
        b.Scalar("amount", x => { reads++; return x.Total; });
    });
    Check(snapshot.Compare(renamed.ExportStructure(t => t.Name)).Count == 0);
    var restored = renamed.RestoreSelection(both);

    var changed = StructureSchema.Define<Line>("line", b =>
        b.Scalar("units", x => { reads++; return (decimal)x.Quantity; }));
    var compatiblePath = changed.RestoreSelection(saved);
    var differences = snapshot.Compare(changed.ExportStructure(t => t.Name));
    Check(differences.Count == 2);
    Check(differences.Single(d => d.FieldId == units.Info.Id) is
        { Kind: StructureDefinitionChangeKind.Modified, Before.ValueTypeId: "Int32", After.ValueTypeId: "Decimal" });
    Check(differences.Single(d => d.FieldId == amount.Info.Id).Kind == StructureDefinitionChangeKind.Removed);
    Throws<ArgumentException>(() => changed.RestoreSelection(both));
    Throws<ArgumentException>(() => original.Without(units).RestoreSelection(saved));

    var grouped = StructureSchema.Define<Order>("order", b => b.Group("delivery", x => x.Shipping,
        StructureSchema.Define<ShippingOptions>("shipping", s => s.Scalar("fee", x => { reads++; return x.Cost; }))));
    var fee = grouped.Select(grouped.GetField<decimal>("delivery", "fee")).SaveSelection();
    var moved = StructureSchema.Define<Order>("order", b => b.Scalar("fee", x => { reads++; return x.Shipping.Cost; }));
    Throws<ArgumentException>(() => moved.RestoreSelection(fee));
    Check(reads == 0);
    Check(restored.Read(new(3, 60m)).Values.Select(v => v.Value).SequenceEqual([3, 60m]));
    Check(compatiblePath.Read(new(7, 20m, 3)).Values.Single().Value is 3m && reads == 3);
}

static void CheckRuleMigration()
{
    // v0.2.0 で明細 7 の「税額」を保存した。アプリは定義に差があれば自動復元を止める。
    var previous = StructureDefinitionSnapshot.FromJson(Fixture("tax-definition"));
    var saved = Fixture("tax-selection");
    int reads = 0;
    IReadOnlyList<Line> Lines(Order order) { reads++; return order.Lines; }
    StructureSchema<Order> Orders(StructureSchema<Line> line, string policy = "line/v1") =>
        StructureSchema.Define<Order>("orders", b => b.Repeat("Lines", Lines, x => x.Id, line, policyId: policy));
    StructureSchema<Line> Tax(decimal rate, string rule) => StructureSchema.Define<Line>("line", b =>
        b.Scalar("tax", x => x.Subtotal * rate, label: _ => "消費税額", contract: new(calculationId: rule)));

    static StructureDefinitionSnapshot Snapshot(StructureSchema<Order> current) =>
        current.ExportStructure(t => t.Name);
    static StructureSchema<Order> Reopen(StructureSchema<Order> current, StructureDefinitionSnapshot expected, string selection)
    {
        if (expected.Compare(Snapshot(current)).Count != 0) throw new InvalidDataException("定義変更を確認してください。");
        return current.RestoreSelection(selection);
    }

    var line = Tax(0.10m, "tax/v1");
    var renamed = Reopen(Orders(line), previous, saved);
    Throws<ArgumentException>(() => Reopen(Orders(line), previous, "{}"));
    var revised = Orders(Tax(0.08m, "tax/v2"));
    var integer = Orders(StructureSchema.Define<Line>("line", b =>
        b.Scalar("tax", x => (int)(x.Subtotal * 0.10m), contract: new(calculationId: "tax/v1"))));
    Check(previous.Compare(Snapshot(revised)).Single() is { Before.CalculationId: "tax/v1", After.CalculationId: "tax/v2" });
    Check(previous.Compare(Snapshot(integer)).Single() is { Before.ValueTypeId: "Decimal", After.ValueTypeId: "Int32" });
    foreach (var changed in new[] { revised, integer })
    {
        // 経路は同じなので選択だけは復元できる。読み取り前に定義を検査する。
        _ = changed.RestoreSelection(saved);
        Throws<InvalidDataException>(() => Reopen(changed, previous, saved));
    }

    var policy = Orders(line, "line/v2");
    var positional = StructureSchema.Define<Order>("orders", b => b.Repeat("Lines", Lines, line));
    var grouped = StructureSchema.Define<Line>("line", b => b.Group("charges", x => x, line));
    var moved = Orders(grouped);
    Check(previous.Compare(Snapshot(policy)).Single() is { Before.KeyPolicyId: "line/v1", After.KeyPolicyId: "line/v2" });
    Check(previous.Compare(Snapshot(positional)).Any(d => d.Before?.Repetition == StructureRepeatKind.KeyedSequence &&
        d.After?.Repetition == StructureRepeatKind.Sequence));
    Check(previous.Compare(Snapshot(moved)).Any(d => d.Kind == StructureDefinitionChangeKind.Removed && d.Before?.CalculationId == "tax/v1"));
    foreach (var changed in new[] { policy, positional, moved })
    {
        Throws<InvalidDataException>(() => Reopen(changed, previous, saved));
        Throws<ArgumentException>(() => changed.RestoreSelection(saved));
    }

    // 親が変わった場合は、同名の項目へ自動で移さず、新しい定義で明細を選び直す。
    var row = moved.GetRepeat<Line>("Lines").ByKey(7);
    var replacement = moved.Select(row.Get(grouped.GetField<decimal>("charges", "tax"))).SaveSelection();
    var updated = StructureDefinitionSnapshot.FromJson(Snapshot(moved).ToJson());
    var reselected = Reopen(moved, updated, replacement);
    // 計算規則 ID を変え忘れると、定義と選択は一致しても値が変わる。
    var undeclared = Reopen(Orders(Tax(0.08m, "tax/v1")), previous, saved);
    Check(reads == 0);
    var input = OrderCase.Before();
    Check(renamed.Read(input).Values.Single().Value is 10m);
    Check(reselected.Read(input).Values.Single().Value is 10m);
    Check(undeclared.Read(input).Values.Single().Value is 8m && reads == 3);
}

static void CheckRequestedRows()
{
    // この画面では明細と単価の型が既知。表示名に依存せず、選んだ項目とキーを保持する。
    foreach (var schema in new[] { ObservedOrder.StructureSchema, StructureSchema.From<ObservedOrder>("order"), ObservedOrder.Define() })
    {
        var lines = schema.GetFields().Single(f => f.MemberId == "Lines");
        var price = schema.GetDescendants(lines).Single(f => f.MemberId == "UnitPrice");
        Check(lines.ElementType == typeof(ObservedLine) && price.ValueType == typeof(decimal));
        var rows = schema.GetRepeat<ObservedLine>(lines.MemberId!);
        var field = rows.Element.GetField<decimal>(price.MemberId!);
        int[] requested = [10, 7, 9];
        var saved = schema.Select(requested.Select(key => rows.ByKey(key).Get(field)).ToArray()).SaveSelection();
        var selected = schema.RestoreSelection(saved);
        var before = new ObservedOrder(OrderCase.Before());
        var after = new ObservedOrder(OrderCase.After());
        var comparison = selected.Compare(before, after);
        var values = comparison.Before.Values.ToArray();
        Check(values is [{ Status: StructureValueStatus.Missing }, { Value: 100m }, { Status: StructureValueStatus.Missing }]);
        Check(values[0].Path is [{ MemberId: "Lines" }] && values[0].Path.Equals(values[2].Path));
        Check(requested.Zip(values).Where(p => p.Second.Status == StructureValueStatus.Missing)
            .Select(p => p.First).SequenceEqual([10, 9]));
        var change = comparison.Changes.Single();
        Check(change.Path.Equals(values[1].Path) && change.Path is [_, { Key: 7 }, _]);
        var collection = schema.GetFields().Single(f => f.MemberId == change.Path[0].MemberId);
        var match = schema.GetDescendants(collection).Single(f => f.MemberId == change.Path[2].MemberId);
        Check(match.SchemaId == price.SchemaId && match.Id == price.Id);
        Check(before.Lines[1].PriceReads == 0 && after.Lines[1].PriceReads == 0);

        var reordered = new ObservedOrder(OrderCase.Before() with { Lines = [new(9, 90m, 1), new(10, 100m, 1)] });
        var present = selected.Read(reordered).Values.ToArray();
        Check(present is [{ Path: [_, { Key: 10 }, _], Value: 100m },
            { Status: StructureValueStatus.Missing }, { Path: [_, { Key: 9 }, _], Value: 90m }]);
    }
}

static void CheckSelectionFeedback()
{
    int reads = 0;
    var line = StructureSchema.Define<Line>("line", b =>
    {
        b.Scalar("Price", x => x.UnitPrice);
        b.Scalar("Quantity", x => x.Quantity);
    });
    var orders = StructureSchema.Define<Order>("orders", b =>
        b.Repeat("Lines", x => { reads++; return x.Lines; }, x => x.Id, line, policyId: "line/v1"));

    // 単価の廃止 ID、正常、同じ明細の重複、数量の旧親 ID、整数の範囲外のキー。
    var saved = Fixture("invalid-selection");
    var errors = Throws<StructureSelectionRestoreException>(() => orders.RestoreSelection(saved)).Errors;
    Check(errors.Select(e => e.SelectionIndex + 1).SequenceEqual([1, 3, 4, 5]));
    Check(errors.Select(e => e.FieldId).SequenceEqual([
        "retired-price", "auto:m:Lines/e/m:Price", "auto:m:Lines/e/m:Quantity", "auto:m:Lines/e/m:Price"]));
    Check(errors.All(e => e.SchemaId == "orders" && !string.IsNullOrWhiteSpace(e.Message)));
    foreach (var broken in new[]
    {
        "{", "{}", "null", """{"selection":{}}""",
        """{"format":"StructuralView.Selection","version":2,"viewId":"orders","selection":{"version":2,"selections":[]}}"""
    })
    {
        var failure = Throws<ArgumentException>(() => orders.RestoreSelection(broken));
        Check(failure is StructureSelectionRestoreException
            { Errors: [{ SelectionIndex: null, SchemaId: null, FieldId: null }] });
    }

    // 利用者の訂正を一括で保存し、次回の読み取りに使う。
    var lines = orders.GetRepeat<Line>("Lines");
    var price = line.GetField<decimal>("Price");
    StructureSelection<Order> Price(int id) => lines.ByKey(id).Get(price);
    var corrected = orders.Select(Price(9), Price(7), Price(10),
        lines.All().Get(line.GetField<int>("Quantity")), Price(8)).SaveSelection();
    var selected = orders.RestoreSelection(corrected);
    Check(reads == 0);

    var order = new Order(new(0m), [new(7, 100m, 3), new(8, 200m, 1)]);
    var empty = order with { Lines = [] };
    var values = selected.Read(order).Values.ToArray();
    Check(reads == 1 && values is [
        { SelectionIndex: 0, Status: StructureValueStatus.Missing }, { SelectionIndex: 1, Value: 100m },
        { SelectionIndex: 2, Status: StructureValueStatus.Missing }, { SelectionIndex: 3, Value: 3 },
        { SelectionIndex: 3, Value: 1 }, { SelectionIndex: 4, Value: 200m }]);
    Check(values[0].Path.Equals(values[2].Path));

    // 全件指定が 0 件でも、後ろの単価は同じ指定位置に対応する。
    Check(selected.Read(empty).Values.Select(v => v.SelectionIndex).SequenceEqual([0, 1, 2, 4]));
    reads = 0;
    var comparison = selected.Compare(order, empty);
    Check(comparison.Before.Values.Select(v => v.SelectionIndex).SequenceEqual([0, 1, 2, 3, 3, 4]));
    Check(comparison.After.Values.Select(v => v.SelectionIndex).SequenceEqual([0, 1, 2, 4]));
    Check(reads == 2);
    Check(orders.Read(order).Values.All(v => v.SelectionIndex is null));
}

static void CheckScopes()
{
    var schema = ObservedOrder.Define();
    var lines = schema.GetRepeat<ObservedLine>("Lines");
    var price = lines.Element.GetField<decimal>("UnitPrice");
    var before = new ObservedOrder(OrderCase.Before());
    var after = new ObservedOrder(Reordered());

    var all = schema.Select(lines.All().Get(price));
    var changes = all.Compare(before, after).Changes.ToArray();
    Check(changes.Count(c => c.Kind == StructureChangeKind.Modified) == 2);
    Check(changes.Single(c => c.Kind == StructureChangeKind.Reordered) is { BeforeOrder: [7, 8], AfterOrder: [8, 7] });

    var positions = ObservedOrder.Define(keyed: false);
    var rows = positions.GetRepeat<ObservedLine>("Lines");
    var second = positions.Select(rows.ByIndex(1).Get(rows.Element.GetField<decimal>("UnitPrice")));
    var change = second.Compare(before, after).Changes.Single();
    Check(change is { Before.Value: 25m, After.Value: 50m, Path: [_, { Index: 1 }, _] });

    var byKey = lines.ByKey(7).Get(price);
    Throws<ArgumentException>(() => schema.Select());
    Throws<ArgumentException>(() => schema.Select(byKey, lines.All().Get(price)));
    Throws<ArgumentException>(() => schema.Select(byKey, lines.ByKey(7).Get(price)));
    Throws<ArgumentException>(() => schema.GetField<decimal>("Lines", "UnitPrice"));
    Throws<ArgumentException>(() => schema.GetField<int>("Shipping", "Cost"));
    Throws<ArgumentException>(() => schema.GetRepeat<ObservedShipping>("Lines"));
    Throws<ArgumentException>(() => lines.ByKey("7"));
    Throws<ArgumentException>(() => lines.ByIndex(0));
    Throws<ArgumentException>(() => rows.ByKey(7));
    Throws<ArgumentOutOfRangeException>(() => rows.ByIndex(-1));
    Throws<ArgumentException>(() => ObservedOrder.Define().Select(byKey));
    Throws<ArgumentException>(() => lines.ByKey(7).Get(rows.Element.GetField<decimal>("UnitPrice")));

    // 保存データから明細の選択範囲だけを取り除いても、全件には広げない。
    var single = schema.Select(byKey);
    var document = JsonNode.Parse(single.SaveSelection())!;
    document["selection"]!["selections"]![0]!["elementSelectors"] = new JsonArray();
    Throws<ArgumentException>(() => schema.RestoreSelection(document.ToJsonString()));

    var duplicate = new ObservedOrder(OrderCase.Before() with { Lines = [new(7, 1m, 1), new(7, 2m, 1)] });
    var result = single.Read(duplicate);
    var error = Throws<ArgumentException>(() => result.Values.ToArray());
    Check(ReferenceEquals(error, Throws<ArgumentException>(() => result.Root.Children.ToArray())));
    Check(duplicate.Lines.All(x => x is { KeyReads: 1, PriceReads: 0 }));
}

static void CheckPredicate()
{
    var schema = ObservedOrder.Define();
    var lines = schema.GetRepeat<ObservedLine>("Lines");
    var price = lines.Element.GetField<decimal>("UnitPrice");
    int tests = 0;
    var selected = schema.Select(lines.Where(price, value =>
    {
        Interlocked.Increment(ref tests);
        return value >= 100m;
    }).Get(price));
    var before = new ObservedOrder(OrderCase.Before());
    var after = new ObservedOrder(Reordered());
    var comparison = selected.Compare(before, after);
    Concurrent(_ =>
    {
        Check(comparison.After.Values.Single() is { Value: 50m, Path: [_, { Key: 7 }, _] });
        Check(comparison.Before.Values.Single().Value is 100m);
        Check(comparison.Changes.Single() is { Before.Value: 100m, After.Value: 50m });
    });
    Check(tests == 4 && before.Lines.Concat(after.Lines).All(x => x.PriceReads == 1));
    Check(!selected.Read(after).Values.Any() && tests == 6);
}

static void CheckPredicateOwner()
{
    int reads = 0;
    var line = StructureSchema.Define<Line>("line", b =>
    {
        b.Scalar("Price", l => l.UnitPrice);
        b.Scalar("Quantity", l => l.Quantity);
    });
    var source = StructureSchema.Define<Order>("orders", b =>
        b.Repeat("Lines", order => order.Lines, l => l.Id, line));
    var lines = source.GetRepeat<Line>("Lines");
    var first = source.Extend(lines, "discount", b =>
        b.Scalar("Amount", l => { ++reads; return l.UnitPrice / 2; }));
    var second = source.Extend(lines, "discount", b =>
        b.Scalar("Amount", l => { ++reads; return l.UnitPrice / 3; }));
    var rows = first.GetRepeat<Line>("Lines");
    var amount = rows.Element.GetField<decimal>("Amount");
    var price = line.GetField<decimal>("Price");
    var quantity = line.GetField<int>("Quantity");
    var raw = rows.Where(amount, x => x == 50m);
    var display = rows.WhereDisplayValue(amount, new StructureStyle
    {
        Culture = System.Globalization.CultureInfo.GetCultureInfo("de-DE"),
        NumberFormat = "F2"
    }, text => text == "50,00");

    // 条件にしか使わない項目でも、別の宣言に差し替えてはならない。
    foreach (var filter in new[] { raw, display })
    {
        Throws<ArgumentException>(() => second.Select(filter.Get(price)));
        Check(reads == 0);
        var selected = first.Select(filter.Get(price), filter.Get(quantity));
        Check(reads == 0);
        Check(selected.Read(OrderCase.Before()).Values.Select(v => v.Value).SequenceEqual([100m, 1]));
        Check(reads == 2);
        reads = 0;
        Throws<NotSupportedException>(() => selected.SaveSelection());
    }
}

static void CheckCaching()
{
    int reads = 0, comparisons = 0;
    var schema = StructureSchema.Define<Line>("line", b => b.Scalar("UnitPrice", x =>
    {
        Interlocked.Increment(ref reads);
        if (x.Quantity == 0) throw new ProbeException();
        return x.UnitPrice;
    }));
    var price = schema.GetField<decimal>("UnitPrice");
    var before = OrderCase.Before().Lines[0];
    var after = OrderCase.After().Lines[0];
    var exact = schema.WithComparer(price, EqualityComparer<decimal>.Create((a, b) =>
    {
        Interlocked.Increment(ref comparisons);
        return a == b;
    })).Select(price);
    var comparison = exact.Compare(before, after);
    Concurrent(i =>
    {
        if (i % 2 == 0) Check(comparison.HasChanges);
        Check(comparison.Changes.Single() is { Before.Value: 100m, After.Value: 50m });
        Check(comparison.Before.Values.Single().Value is 100m);
        Check(comparison.After.Root.Children.Single().Value is 50m);
    });
    Check(reads == 2 && comparisons == 1);

    var unchanged = exact.Compare(before, after with { UnitPrice = before.UnitPrice });
    Concurrent(_ => Check(!unchanged.HasChanges && !unchanged.Changes.Any()));
    Check(reads == 4 && comparisons == 2);
    var sameRange = schema.WithComparer(price, EqualityComparer<decimal>.Create(
        (a, b) => decimal.Floor(a / 1000m) == decimal.Floor(b / 1000m),
        a => decimal.Floor(a / 1000m).GetHashCode())).Select(price);
    Check(!sameRange.Compare(before, after).HasChanges && comparison.HasChanges);
    Check(reads == 6 && comparisons == 2);

    var failedRead = exact.Read(before with { Quantity = 0 });
    SameFailure(i =>
    {
        if (i % 2 == 0) _ = failedRead.Values.Single();
        else _ = failedRead.Root.Children.Single();
    });
    Check(reads == 7);
    var failedCompare = schema.WithComparer(price, EqualityComparer<decimal>.Create((_, _) =>
    {
        Interlocked.Increment(ref comparisons);
        throw new ProbeException();
    })).Select(price).Compare(before, after);
    SameFailure(i =>
    {
        if (i % 2 == 0) _ = failedCompare.HasChanges;
        else _ = failedCompare.Changes.ToArray();
    });
    Check(failedCompare.Before.Values.Single().Value is 100m);
    Check(failedCompare.After.Values.Single().Value is 50m);
    Check(reads == 9 && comparisons == 3);

    static void SameFailure(Action<int> read)
    {
        ProbeException? first = null;
        Concurrent(i =>
        {
            var error = Throws<ProbeException>(() => read(i));
            Interlocked.CompareExchange(ref first, error, null);
            Check(ReferenceEquals(first, error));
        });
        Check(ReferenceEquals(first, Throws<ProbeException>(() => read(0))));
    }
}

static void CheckPriceSharing()
{
    int lookups = 0;
    decimal Lookup(Line line)
    {
        if (line.Id != 7) throw new InvalidOperationException("選択外の明細の単価を取得しました。");
        Interlocked.Increment(ref lookups);
        return line.UnitPrice;
    }

    var input = new Line(7, 100m, 2);
    // 別の取得関数の中で同じ処理を呼んでも、自動的には共有されない。
    var direct = StructureSchema.Define<Line>("direct", b =>
    {
        b.Scalar("UnitPrice", Lookup);
        b.Scalar("Total", x => Lookup(x) * x.Quantity);
        b.Scalar("Tax", x => Lookup(x) * x.Quantity * 0.10m);
    });
    var result = direct.Read(input);
    Check(result.Values.Count() == 3 && lookups == 3);
    _ = result.RenderMarkdown();
    Check(lookups == 3);

    lookups = 0;
    var amounts = PricedLine.Define();
    var prices = amounts.MapSource<Line>(line => new PricedLine(line, Lookup));
    var total = prices.GetField<decimal>("Total");
    var ids = prices.GetFields().Select(f => f.MemberId).ToList();
    int totalIndex = ids.IndexOf("Total"), taxIndex = ids.IndexOf("Tax");
    Check(total.Info.Contract?.CalculationId == "line-total/v1");
    Check(prices.Select(prices.GetField<int>("Quantity")).Read(input).Values.Single().Value is 2);
    var read = prices.Read(input);
    Check(lookups == 0);
    Concurrent(i =>
    {
        var node = read.Root.Children[i % 2 == 0 ? taxIndex : totalIndex];
        Check(node.Value is decimal value && value == (i % 2 == 0 ? 20m : 200m));
    });
    _ = read.ForDisplay(new());
    _ = read.RenderHtml();
    Check(lookups == 1);
    Check(prices.Select(total).Read(input).Values.Single().Value is 200m && lookups == 2);

    // 左右で ID が同じ明細だけを追う。行を準備しても選択外の単価は取得しない。
    var orders = StructureSchema.Define<Order>("orders", b => b.Repeat("Lines",
        order => order.Lines.Select(line => new PricedLine(line, Lookup)).ToArray(),
        item => item.Id, amounts));
    var row = orders.GetRepeat<PricedLine>("Lines").ByKey(7);
    var selection = orders.Select(row.Get(amounts.GetField<decimal>("UnitPrice")),
        row.Get(amounts.GetField<decimal>("Total")), row.Get(amounts.GetField<decimal>("Tax")));
    var selected = orders.RestoreSelection(selection.SaveSelection());
    var before = OrderCase.Before();
    var after = Reordered();
    lookups = 0;
    for (int attempt = 1; attempt <= 2; attempt++)
    {
        var comparison = selected.Compare(before, after);
        Check(lookups == (attempt - 1) * 2);
        Concurrent(i =>
        {
            if (i % 2 == 0) Check(comparison.Before.Values.Select(v => v.Value).SequenceEqual([100m, 100m, 10m]));
            else Check(comparison.After.Values.Select(v => v.Value).SequenceEqual([50m, 100m, 10m]));
        });
        Check(comparison.Changes.Single().Path is [_, { Key: 7 }, { MemberId: "UnitPrice" }]);
        Check(comparison.ForDisplay(new()).ChangeCount == 1);
        _ = comparison.RenderMarkdown();
        Check(lookups == attempt * 2);
    }

    // 一度失敗した参照もその読み取りの中だけで共有する。
    int attempts = 0;
    var failing = amounts.MapSource<Line>(line => new PricedLine(line, _ =>
    {
        Interlocked.Increment(ref attempts);
        throw new ProbeException();
    }));
    var first = failing.Read(input);
    var failure = Throws<ProbeException>(() => _ = first.Root.Children[totalIndex].Value);
    Check(ReferenceEquals(failure, Throws<ProbeException>(() => _ = first.Root.Children[taxIndex].Value)) && attempts == 1);
    Throws<ProbeException>(() => failing.Read(input).RenderMarkdown());
    Check(attempts == 2);
}

static void Concurrent(Action<int> action)
{
    const int count = 6;
    using var start = new Barrier(count);
    var tasks = Enumerable.Range(0, count).Select(i => Task.Factory.StartNew(() =>
    {
        start.SignalAndWait();
        action(i);
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
    Task.WaitAll(tasks);
}

static T Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T error) { return error; }
    throw new InvalidOperationException($"{typeof(T).Name} が発生しませんでした。");
}

static void CheckStates()
{
    var line = StructureSchema.Define<NoteLine>("line", b => b.Scalar("Note", x => x.Note));
    var schema = StructureSchema.Define<Notes>("notes", b => b.Repeat("Lines", x => x.Lines, x => x.Id, line));
    var lines = schema.GetRepeat<NoteLine>("Lines");
    var note = line.GetField<string?>("Note");
    var all = schema.Select(lines.All().Get(note));
    var selected = schema.Select(lines.ByKey(7).Get(note));
    var empty = new Notes([]);
    var missing = new Notes([new(8, "対象外")]);
    var parentNull = new Notes(null);
    var valueNull = new Notes([new(7, null)]);

    Check(!all.Read(empty).Values.Any());
    Check(!all.Compare(empty, empty).Before.Values.Any());
    Missing(selected.Read(missing));
    NullParent(selected.Read(parentNull));
    NullValue(selected.Read(valueNull));

    var added = selected.Compare(missing, valueNull);
    var changed = selected.Compare(parentNull, valueNull);
    for (int i = 0; i < 2; i++)
    {
        Missing(added.Before);
        NullValue(added.After);
        Check(added.Changes.Single() is { Kind: StructureChangeKind.Added, After.Path: [_, { Key: 7 }] });
        NullParent(changed.Before);
        NullValue(changed.After);
        Check(changed.Changes.Single() is { Kind: StructureChangeKind.Modified, Path: [{ MemberId: "Lines" }] });
    }

    static void Missing(StructureTree result)
    {
        Check(result.Values.Single() is { Status: StructureValueStatus.Missing, Node: null, Path: [{ MemberId: "Lines" }] });
        Check(result.Root.Children.Single() is { Kind: StructureNodeKind.Group, Children.Count: 0 });
    }
    static void NullParent(StructureTree result)
    {
        Check(result.Values.Single() is { SelectionIndex: 0, Status: StructureValueStatus.NullAncestor, Node: null, Path: [{ MemberId: "Lines" }] });
        Check(result.Root.Children.Single() is { Kind: StructureNodeKind.Scalar, Value: null });
    }
    static void NullValue(StructureTree result)
    {
        var value = result.Values.Single();
        Check(value is { Status: StructureValueStatus.Present, Node.Value: null, Value: null });
        Check(value.ValueType == typeof(string));
        Check(value.Path is [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "Note" }]);
        Check(result.Root.Children.Single().Children.Single().Children.Single().Path.Equals(value.Path));
    }
}

static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? expression = null)
{
    if (!ok) throw new InvalidOperationException($"期待値と一致しません。{expression}");
}

internal sealed record Notes(IReadOnlyList<NoteLine>? Lines);
internal sealed record RenamedLine(int Count, decimal Total);
internal sealed record NoteLine(int Id, string? Note);
internal sealed class ProbeException : Exception;

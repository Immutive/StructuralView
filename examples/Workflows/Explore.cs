using System.Globalization;
using Immutive.StructuralView;

namespace Workflows;

internal static class Explore
{
    private sealed record Inventory(Depot[] Depots);
    private sealed record Depot(string Code, [property: StructureDisplayName("On hand")] decimal Kg, Plan Supply);
    private sealed record Plan(Slot Bin, decimal[] Deliveries);
    private sealed record Slot(int Row, int Column);
    private sealed record Reserves(Dictionary<string, decimal[,]> ByDepot);

    public static string Run(int input)
    {
        // A supplier may reorder rows and change the spelling of a depot code between stock counts.
        // 棚卸しのたびに、仕入先のデータで倉庫の並び順やコードの表記が変わることがある。
        var source = StructureSchema.From<Inventory>("stock");
        var positions = source.GetRepeat<Depot>(nameof(Inventory.Depots));
        var keyed = source.WithKey(positions, d => d.Code.Trim(), StringComparer.OrdinalIgnoreCase, "depot-trim-ci/v1");
        var all = keyed.GetRepeat(positions);
        var stock = keyed.WithFieldId(all.All().Get(all.Element.GetField(d => d.Kg)), "stock-kg")
            .ExtendAll("picking", "Label", (Slot b) => $"R{b.Row + 1}/C{b.Column + 1}", out var label);
        var depots = stock.GetRepeat(positions);
        var kg = depots.Element.GetField(d => d.Kg);
        var scope = stock.GetFields().Single(f => f.MemberId == nameof(Inventory.Depots));
        // The saved ID belongs to the column under Depots. Compare field IDs within the element schema.
        // 保存した ID は倉庫一覧に配置した列を指す。項目 ID 同士は倉庫一つ分の定義内で照合する。
        var saved = new StructureFieldReference(stock.Id, "stock-kg");
        if (!stock.TryGetField(saved.SchemaId, saved.FieldId, out var column) || column.MemberId is null ||
            depots.Element.GetField<decimal>(column.MemberId).Id != kg.Id)
            throw new InvalidOperationException("The saved column no longer identifies the stock quantity.");

        var north = new Depot(" NORTH ", input + 2m, new(new(1, 0), [0.1m, 0.5m]));
        var west = new Depot("West", input + 0.4m, new(new(0, 0), []));
        var south = new Depot("South", input + 8m, new(new(0, 1), []));
        var before = new Inventory([north, west, south]);
        var after = new Inventory([south, west, north with { Code = "north", Kg = input - 0.4m }]);

        // A search for the rounded label finds two rows. Only one actually falls below the order weight.
        // 丸めた表示で検索すると 2 行が一致する。実際の重量が注文量を下回るのは 1 行だけ。
        var style = new StructureStyle { Culture = CultureInfo.InvariantCulture, NumberFormat = "0" };
        string query = input.ToString(style.Culture);
        bool Matches(string text) => text == query;
        bool Short(decimal quantity) => quantity < input;

        decimal[] Quantities(StructureSelection<Inventory> selected) =>
            stock.Select(selected).Read(after).Values.Select(v => (decimal)v.Value!).ToArray();
        var search = stock.GetSelection(column, StructureElementSelector.WhereDisplayValue(scope, column, style, Matches));
        var rounded = Quantities(depots.WhereDisplayValue(kg, style, Matches).Get(kg));
        if (!rounded.SequenceEqual([west.Kg, input - 0.4m]) || !Quantities(search).SequenceEqual(rounded))
            throw new InvalidOperationException("The search must include both matching labels.");

        // Match the runtime filter to the typed comparison by field identity, independently of the label.
        // 画面の検索条件と型付きの比較を、表示名に依存せず項目 ID で結び付ける。
        var filter = stock.GetSelection(column, StructureElementSelector.Where<decimal>(scope, column, Short));
        var comparison = stock.Select(depots.Where(kg, Short).Get(kg)).Compare(before, after);
        var change = comparison.Changes.Single();
        var row = stock.Select(filter).Read(after).ForDisplay(style).Values.Single();
        if (change.Kind != StructureChangeKind.Modified || !Equals(change.Before?.Value, north.Kg) ||
            change.After?.Value is not decimal remaining || remaining != input - 0.4m ||
            !stock.TryGetField(change, out var changed) || !stock.TryGetField(row, out var shown) ||
            changed.Reference != saved || shown.Reference != saved || row.Text != query ||
            !row.GetSourcePath().Equals(change.After.Path) || row.GetSourcePath()[1].Key is not string code)
            throw new InvalidOperationException("The shortage must identify the same depot and column in both views.");

        // Only the first scheduled delivery arrives before dispatch. A later truck can refill the reserve.
        // 出荷に間に合うのは次の入荷だけ。後の便で予備棚を補充できるかも確かめる。
        var plan = depots.ByKey(code).Group(depots.Element.GetGroup<Plan>(nameof(Depot.Supply)));
        var deliveries = plan.Repeat(plan.Definition.GetRepeat<decimal>(nameof(Plan.Deliveries)));
        var first = deliveries.ByIndex(0).Get(deliveries.Element.GetField<decimal>());
        var schedule = stock.GetDescendants(scope).Single(f => f.MemberId == nameof(Plan.Deliveries));
        var amount = stock.GetFields(schedule).Single();
        decimal[] Incoming(StructureElementSelector period) =>
            Quantities(stock.GetSelection(amount, StructureElementSelector.ByKey(scope, code), period));
        decimal arriving = Incoming(StructureElementSelector.ByIndex(schedule, 0)).Single();
        decimal needed = input - remaining - arriving;
        if (arriving != Quantities(first).Single() || needed != 0.3m ||
            Incoming(StructureElementSelector.All(schedule)).Sum() < input - remaining)
            throw new InvalidOperationException("Check which delivery is available before dispatch.");

        var bin = plan.GroupOf(plan.Definition.GetGroup<Slot>(nameof(Plan.Bin)));
        var address = stock.Select(bin.Get(bin.Definition.GetField(s => s.Row)),
            bin.Get(bin.Definition.GetField(s => s.Column)), bin.Get(label)).Read(after).Values.Select(v => v.Value).ToArray();
        if (address is not [int r, int c, string location] || location != "R2/C1")
            throw new InvalidOperationException("The picking label must match the reserve bin.");
        var depot = CheckReserve(after, code, r, c, needed);
        string heading = kg.GetDisplayName(style.Culture);
        return FormattableString.Invariant(
            $"{depot} · {heading} {remaining} kg + {arriving} kg inbound + {needed} kg from {location} = {input} kg");
    }

    private static string CheckReserve(Inventory inventory, string code, int row, int column, decimal needed)
    {
        // Validate depot registration first. Use the spelling stored in the reserve map on the picking ticket.
        // 予備棚の登録漏れを確認し、出庫票には辞書に登録された表記で倉庫名を載せる。
        var data = new Reserves(new(StringComparer.OrdinalIgnoreCase)
        {
            ["North"] = new decimal[,] { { 0, 0 }, { 0.7m, 0 } },
            ["West"] = new decimal[1, 1],
            ["South"] = new decimal[1, 2]
        });
        var schema = StructureSchema.From<Reserves>("reserves");
        var warehouses = schema.GetRepeat<decimal[,]>(nameof(Reserves.ByDepot));
        var registered = schema.Select(warehouses.AllKeys()).Read(data).Values.Select(v => (string)v.Value!);
        if (inventory.Depots.Select(d => d.Code.Trim()).Except(registered, StringComparer.OrdinalIgnoreCase).Any())
            throw new InvalidOperationException("A depot has no reserve map.");

        var grid = warehouses.ByKey(code).Repeat(warehouses.Element.GetRepeat<decimal>("Cells"));
        var cell = grid.ByCoordinate(row, column).Get(grid.Element.GetField<decimal>());
        var pick = schema.Select(warehouses.Key(code), cell).Read(data).Values.Select(v => v.Value).ToArray();
        var map = schema.GetFields().Single();
        var cells = schema.GetDescendants(map).Single(f => f.MemberId == "Cells");
        var quantity = schema.GetFields(cells).Single(f => !f.IsMapKey);
        var lookup = schema.GetSelection(quantity, StructureElementSelector.ByKey(map, code),
            StructureElementSelector.ByCoordinate(cells, row, column));
        if (pick is not [string name, decimal available] || name != "North" || available < needed ||
            !Equals(schema.Select(lookup).Read(data).Values.Single().Value, available))
            throw new InvalidOperationException("The selected bin cannot cover the shortage.");
        return name;
    }
}

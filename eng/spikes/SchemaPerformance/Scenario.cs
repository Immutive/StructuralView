using Immutive.StructuralView;

internal sealed record Scenario(string Name, StructureSchema<Order> Schema, bool Cost, string? Hidden = null)
{
    internal StructureStyle Style { get; } = Hidden is null ? new() :
        new StructureStyle().WithMember<Line>(Hidden, new() { Hidden = true });

    private void Check(bool ok, string operation)
    {
        if (!ok) throw new InvalidOperationException($"{Name} の{operation}が一致しません。");
    }

    private (int Id, string Member) Location(StructurePath path)
    {
        Check(path is [{ MemberId: nameof(Order.Lines) }, { Key: int }, { MemberId: not null }], "経路");
        return ((int)path[1].Key!, path[2].MemberId!);
    }

    internal StructureComparison Validate(Input input, Calls calls, int changed)
    {
        // 同じ並びで同じキー集合の入力について、型付きの列を直接比較する。
        var expected = new List<((int Id, string Member) Location, object Before, object After)>();
        foreach (var (a, b) in input.Before.Lines.Zip(input.After.Lines))
        {
            if (Cost && a.Cost != b.Cost) expected.Add(((b.Id, nameof(Line.Cost)), a.Cost, b.Cost));
            if (a.Quantity != b.Quantity) expected.Add(((b.Id, nameof(Line.Quantity)), a.Quantity, b.Quantity));
            if (a.UnitPrice != b.UnitPrice) expected.Add(((b.Id, nameof(Line.UnitPrice)), a.UnitPrice, b.UnitPrice));
        }
        var visible = expected.Where(d => d.Location.Member != Hidden).ToArray();
        calls.Reset();
        var comparison = Schema.Compare(input.Before, input.After);
        var found = comparison.Changes.Select(c =>
        {
            Check(c.Kind == StructureChangeKind.Modified, "変更種別");
            return (Location(c.Path), c.Before!.Value!, c.After!.Value!);
        }).ToArray();
        Check(found.Length == changed * (Cost ? 3 : 2) && expected.SequenceEqual(found), "差分");
        const int total = Input.Size * 2;
        calls.Require(total, total, Cost ? total : 0, Name + " 比較");

        void CheckDisplay(StructureDisplayComparison display)
        {
            Check(display.ChangeCount == expected.Count && display.HiddenChangeCount == expected.Count - visible.Length &&
                display.PartiallyVisibleChangeCount == 0 && display.UnrepresentedChangeCount == 0, "表示集計");
            var nodes = display.After.Values.ToDictionary(n => Location(n.GetSourcePath()));
            Check(nodes.Count == visible.Length && display.Before.Values.Count() == visible.Length, "表示数");
            foreach (var (location, before, after) in visible)
            {
                var right = nodes[location];
                var left = display.GetCounterpart(right)!;
                Check(Location(left.GetSourcePath()) == location && left.Text == before.ToString() &&
                    right.Text == after.ToString() && right.ChangeKind == StructureChangeKind.Modified, "表示の左右対応");
            }
        }

        CheckDisplay(comparison.ForDisplay(Style));
        Check(comparison.Changes.Count() == expected.Count, "再列挙");
        calls.Require(0, 0, 0, Name + " 再利用");
        CheckDisplay(Schema.Compare(input.Before, input.After).ForDisplay(Style));
        calls.Require(total, total, Cost ? total : 0, Name + " 比較と表示");

        var values = Schema.Read(input.After).ForDisplay(Style).Values.ToDictionary(n => Location(n.GetSourcePath()), n => n.Text);
        foreach (var line in input.After.Lines)
        {
            Check(values.Remove((line.Id, nameof(Line.UnitPrice)), out string? price) && price == line.UnitPrice.ToString(), "単価");
            if (Hidden != nameof(Line.Quantity))
                Check(values.Remove((line.Id, nameof(Line.Quantity)), out string? qty) && qty == line.Quantity.ToString(), "数量");
            if (Cost && Hidden != nameof(Line.Cost))
                Check(values.Remove((line.Id, nameof(Line.Cost)), out string? cost) && cost == line.Cost.ToString(), "原価");
        }
        Check(values.Count == 0, "表示対象");
        calls.Require(Input.Size, Input.Size, Cost ? Input.Size : 0, Name + " 読み取りと表示");
        Console.WriteLine($"# {changed}/{Name} 変更 {found.Length} 件、表示 {visible.Length} 件、比較の原価取得 {(Cost ? total : 0)} 回");
        return comparison;
    }
}

using System.Runtime.CompilerServices;
using Immutive.StructuralView;

internal static class TreeReuse
{
    internal static void Check()
    {
        Search();
        CompareOnce();
        PriceFilter();
        Failure();
        Reuse();
    }

    private static StructureSchema<Order> Define(Func<Line, decimal> read, bool exact = false)
    {
        var line = StructureSchema.Define<Line>("line", b => b.Scalar("UnitPrice", read));
        return StructureSchema.Define<Order>("order", b =>
            b.Repeat("Lines", x => x.Lines, x => x.Id, line,
                exact ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase, policyId: exact ? "exact" : "ignore-case"));
    }

    private static void Search()
    {
        int reads = 0;
        decimal Read(Line line) { reads++; return line.UnitPrice; }
        var schema = Define(Read);
        var lines = schema.GetRepeat<Line>("Lines");
        var price = lines.Element.GetField<decimal>("UnitPrice");
        StructureSelection<Order> Choose(string key) => lines.ByKey(key).Get(price);

        var order = new Order("order", [new("a", 100), new("b", 200)]);
        var requested = schema.Select(Choose("B"), Choose("c"), Choose("d")).Read(order);
        var values = requested.Values.ToArray();
        Assert(reads == 1 && values is [
            { Value: 200m, Path: [_, { Key: "b" }, _] },
            { Status: StructureValueStatus.Missing, SelectionIndex: 1, Node: null },
            { Status: StructureValueStatus.Missing, SelectionIndex: 2, Node: null }]);
        Assert(values[1].Path.Equals(values[2].Path));

        // 既知のパスを別の選択で探す。対象に達するまでに先頭の単価も読む。
        var path = values[0].Path;
        var all = schema.Select(lines.All().Get(price)).Read(order);
        Assert(reads == 1);
        Assert(all.Values.First(v => v.Path.Equals(path)).Value is 200m && reads == 3);
        var index = all.Values.ToDictionary(v => v.Path);
        Assert(index[path].Value is 200m && all.Root.Children[0].Children[1].Children[0].Value is 200m && reads == 3);

        // 同じキーの表記でも、照合規則の異なる注文の位置は索引に混ぜない。
        var exact = Define(Read, exact: true);
        var other = exact.Read(order).Values.Last();
        Assert(schema.Id == exact.Id && other.Path[1].Key is "b" && !index.ContainsKey(other.Path) && reads == 5);

        // 同じ規則、同じ項目 ID でも、取得関数の意味までパスでは検証できない。
        var discounted = Define(line => line.UnitPrice / 2);
        var discount = discounted.Read(order).Values.Last();
        Assert(schema.Id == discounted.Id && discount.Path.Equals(path));
        Assert(discount.Value is 100m && index[discount.Path].Value is 200m);
    }

    private static void CompareOnce()
    {
        var before = new Order("order", [new("a", 100)]);
        var after = new Order("order", [new("A", 50)]);
        (int Before, int After) reads = (0, 0);
        var schema = Define(line =>
        {
            if (ReferenceEquals(line, before.Lines[0])) reads.Before++;
            else reads.After++;
            return line.UnitPrice;
        });
        var prior = schema.Read(before);
        Assert(prior.Values.Single().Value is 100m && reads == (1, 0));

        // 先に Read した単価は別の評価。両入力があれば Compare から片側だけを先に表示できる。
        var comparison = schema.Compare(before, after);
        Assert(reads == (1, 0));
        Assert(comparison.Before.Values.Single().Value is 100m && reads == (2, 0));
        Assert(comparison.Changes.Single() is { Before.Value: 100m, After.Value: 50m } && reads == (2, 1));
        Assert(comparison.After.Values.Single().Value is 50m && prior.Values.Single().Value is 100m && reads == (2, 1));
    }

    private static void PriceFilter()
    {
        int reads = 0;
        var schema = Define(line => { reads++; return line.UnitPrice; });
        var lines = schema.GetRepeat<Line>("Lines");
        var price = lines.Element.GetField<decimal>("UnitPrice");
        var selected = schema.Select(lines.Where(price, x => x >= 100m).Get(price));
        var before = new Order("order", [new("a", 100)]);
        var after = new Order("order", [new("A", 50)]);

        // 各入力だけで絞り込むと、値下げした明細は変更後の結果から消える。
        Assert(selected.Read(before).Values.Single().Value is 100m);
        Assert(!selected.Read(after).Values.Any() && reads == 2);

        // 比較では変更前が条件を満たすので、変更後の単価にも到達できる。
        var comparison = selected.Compare(before, after);
        Assert(comparison.After.Values.Single().Value is 50m && reads == 4);
        Assert(comparison.Changes.Single() is { Kind: StructureChangeKind.Modified, Before.Value: 100m, After.Value: 50m });
        Assert(comparison.Before.Values.Single().Value is 100m && reads == 4);
    }

    private static void Failure()
    {
        int attempts = 0;
        var error = new InvalidOperationException("単価を取得できません。");
        var schema = Define(line =>
        {
            if (line.UnitPrice >= 0) return line.UnitPrice;
            attempts++;
            throw error;
        });
        var order = new Order("order", [new("a", 100), new("b", -1)]);
        var tree = schema.Read(order);
        Assert(tree.Values.First().Value is 100m && attempts == 0);
        ExpectFailure(tree);
        ExpectFailure(tree);
        Assert(attempts == 1 && tree.Values.First().Value is 100m);
        var retry = schema.CompareTrees(tree, schema.Read(new("order", [new("a", 100), new("b", 50)])));
        bool failed = false;
        try { _ = retry.Changes.ToArray(); }
        catch (InvalidOperationException e) when (ReferenceEquals(e, error)) { failed = true; }
        Assert(failed && attempts == 1);
        ExpectFailure(schema.Read(order));
        Assert(attempts == 2);

        void ExpectFailure(StructureTree result)
        {
            try { _ = result.Values.Last(); }
            catch (InvalidOperationException e) when (ReferenceEquals(e, error)) { return; }
            throw new InvalidOperationException("到達した項目の例外を確認できません。");
        }
    }

    private static void Reuse()
    {
        int reads = 0;
        var schema = Define(line => { reads++; return line.UnitPrice; });
        var before = new Order("before", [new("a", 200), new("b", 100)]);
        var after = new Order("after", [new("a", 200), new("B", 50)]);
        var lines = schema.GetRepeat<Line>("Lines");
        var price = lines.Element.GetField<decimal>("UnitPrice");
        var target = schema.Select(lines.ByKey("b").Get(price)).Read(before).Values.Single().Path;

        reads = 0;
        var left = schema.Read(before);
        var right = schema.Read(after);
        Assert(!schema.CompareTrees(right, right).HasChanges && reads == 0);
        var compared = schema.CompareTrees(left, right);
        Assert(reads == 0);
        Assert(left.TryGetNode(target, out var x) && x.Value is 100m && reads == 1);
        Assert(right.TryGetNode(target, out var y) && y.Value is 50m && y.Path[1].Key is "B" && reads == 2);
        Assert(right.TryGetNode(StructurePath.Root, out var root) && ReferenceEquals(root, right.Root));
        Assert(compared.Changes.Single() is { Kind: StructureChangeKind.Modified, After.Value: 50m } && reads == 4);
        Assert(schema.CompareTrees(left, right).After.Values.Count() == 2 && reads == 4);
        Assert(!schema.Read(new("empty", [])).TryGetNode(target, out var absent) && absent is null);
        Assert(!Define(l => l.UnitPrice, exact: true).Read(after).TryGetNode(target, out _));

        var selected = schema.Select(lines.Where(price, p => p >= 100m).Get(price));
        reads = 0;
        var a = selected.Read(before);
        var b = selected.Read(after);
        Assert(a.Values.Count() == 2 && b.Values.Count() == 1 && reads == 4);
        Assert(!b.TryGetNode(target, out _));
        var reused = selected.CompareTrees(a, b);
        Assert(reused.Changes.Single() is { Kind: StructureChangeKind.Modified, Before.Value: 100m, After.Value: 50m });
        Assert(reused.After.Values.Last() is { SelectionIndex: 0, Value: 50m });
        Assert(reused.After.TryGetNode(target, out var hit) && hit.Value is 50m && reads == 4);
        Assert(!b.TryGetNode(target, out _));

        // 不一致は入力を読む前に拒否する。比較の片側は既に相手の絞り込みに依存している。
        reads = 0;
        Reject(() => schema.CompareTrees(left, Define(l => l.UnitPrice / 2).Read(after)));
        Reject(() => schema.CompareTrees(left, selected.Read(after)));
        Reject(() => selected.CompareTrees(a, schema.Select(lines.All().Get(price)).Read(after)));
        Reject(() => selected.CompareTrees(a, reused.After));
        Assert(reads == 0);

        static void Reject(Action compare)
        {
            try { compare(); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("取得元が異なるツリーが混在しました。");
        }
    }

    private static void Assert(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition) throw new InvalidOperationException(expression);
    }
}

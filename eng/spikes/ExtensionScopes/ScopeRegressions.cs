using System.Runtime.CompilerServices;
using Immutive.StructuralView;

internal static class ScopeRegressions
{
    private sealed record Component(int Id, int Quantity, Component[] Children);

    internal static void Check()
    {
        ReadSibling(fail: false);
        ReadSibling(fail: true);
        DuplicateKeys(laterFailure: false);
        DuplicateKeys(laterFailure: true);
        CompareGrandchildren(all: false);
        CompareGrandchildren(all: true);
        Console.WriteLine("追加項目の再入、失敗の共有、重複キー、孫の並行比較を確認しました。");
    }

    private static void ReadSibling(bool fail)
    {
        int quantities = 0, costs = 0;
        var input = new Component(1, 3, []);
        var source = StructureSchema.Define<Component>("part", b =>
            b.Scalar("Quantity", p => { Interlocked.Increment(ref quantities); return p.Quantity; }));
        var quantityPath = source.Read(input).Values.Single().Path;
        quantities = 0;
        var failure = new InvalidOperationException("金額を計算できません。");
        StructureTree tree = null!;
        int Price(Component p)
        {
            Require(Interlocked.Increment(ref costs) == 1);
            // 金額の評価中に同じツリーの数量を取得できる。金額自身の再評価は拒否する。
            Require(tree.TryGetNode(quantityPath, out var node) && node.Value is 3);
            Throws<InvalidOperationException>(() => tree.Values.First());
            if (fail) throw failure;
            return p.Quantity * 100;
        }

        StructureAddedField<Component, int> cost = null!;
        var quote = source.ExtendAll<Component>("pricing", b => cost = b.Scalar("Cost", Price));
        tree = quote.Select(cost, source.GetField<int>("Quantity")).Read(input);
        Require(quantities == 0 && costs == 0);
        Parallel.For(0, 16, i =>
        {
            if (fail)
                Require(ReferenceEquals(failure, Throws<InvalidOperationException>(() => tree.Values.First())));
            else
                Require(tree.Values.First().Value is 300);
        });
        Require(tree.TryGetNode(quantityPath, out var quantity) && quantity.Value is 3);
        Require(quantities == 1 && costs == 1);
    }

    private static void DuplicateKeys(bool laterFailure)
    {
        int keys = 0, costs = 0;
        var failure = new InvalidOperationException("最後のキーを取得できません。");
        int Key(Component p)
        {
            keys++;
            return p.Id < 0 ? throw failure : p.Id;
        }

        var source = StructureSchema.Define<Component>("part", b =>
        {
            b.Scalar("Quantity", p => p.Quantity);
            b.RepeatSelf("Children", p => p.Children, Key);
        });
        var children = source.GetRepeat<Component>("Children");
        StructureAddedField<Component, int> cost = null!;
        var quote = source.ExtendShared(source, "pricing", b =>
            cost = b.Scalar("Cost", p => { costs++; return p.Quantity * 100; }));
        var tree = quote.Select(children.ByKey(2).Get(cost)).Read(new(1, 0,
            [new(2, 1, []), new(2, 2, []), new(laterFailure ? -1 : 4, 3, [])]));
        Require(keys == 0 && costs == 0);
        // 先頭の重複を報告する前に全要素のキーを取得する。後続の取得失敗が優先する。
        var error = Throws<Exception>(() => tree.Values.Single());
        Require(laterFailure ? ReferenceEquals(failure, error) : error is ArgumentException);
        Require(ReferenceEquals(error, Throws<Exception>(() => tree.Values.Single())));
        Require(keys == 3 && costs == 0);
    }

    private static void CompareGrandchildren(bool all)
    {
        int keys = 0, costs = 0;
        var source = StructureSchema.Define<Component>("part", b =>
        {
            b.Scalar("Quantity", p => p.Quantity);
            b.RepeatSelf("Children", p => p.Children, p => { Interlocked.Increment(ref keys); return p.Id; });
        });
        var children = source.GetRepeat<Component>("Children");
        var nested = children.ByKey(2).Repeat(children.Element.GetRepeat<Component>("Children"));
        StructureAddedField<Component, int> cost = null!;
        var quote = source.ExtendAll<Component>("pricing", b =>
            cost = b.Scalar("Cost", p => { Interlocked.Increment(ref costs); return p.Quantity * 100; }));
        var selected = quote.Select((all ? nested.All() : nested.ByKey(131)).Get(cost));
        static Component Input(int quantity) => new(1, 0,
            [new(2, 0, Enumerable.Range(3, 256).Select(id =>
                new Component(id, id == 131 ? quantity : 1, [])).ToArray()), new(300, 0, [])]);

        var comparison = selected.Compare(Input(3), Input(5));
        Require(keys == 0 && costs == 0);
        Parallel.For(0, 16, i =>
        {
            var tree = i % 2 == 0 ? comparison.Before : comparison.After;
            var value = tree.Values.Single(v => v.Path[^2].Key is 131);
            Require(tree.TryGetNode(value.Path, out var node) && Equals(node.Value, value.Value));
            var change = comparison.Changes.Single();
            Require(change is { Kind: StructureChangeKind.Modified, Before.Value: 300, After.Value: 500 });
            Require(change.Path[^2].Key is 131);
        });
        Require(keys == 2 * (2 + 256) && costs == 2 * (all ? 256 : 1));
    }

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new Exception($"{typeof(T).Name} が必要です。");
    }

    private static void Require(bool result, [CallerArgumentExpression(nameof(result))] string? test = null)
    {
        if (!result) throw new Exception(test);
    }
}

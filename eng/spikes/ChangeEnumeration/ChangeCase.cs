using Immutive.StructuralView;

// 参照型の比較対象。各変更が 1 個のオブジェクトとなり、型パターンで値を取り出せる。
internal abstract class ChangeCase
{
    private ChangeCase() { }

    internal sealed class Modified<T>(T before, T after) : ChangeCase
    {
        internal readonly T Before = before, After = after;
    }

    internal sealed class Added(int id) : ChangeCase { internal readonly int Id = id; }
    internal sealed class Removed(int id) : ChangeCase { internal readonly int Id = id; }
    internal sealed class Reordered(int[] before, int[] after) : ChangeCase
    {
        internal readonly int[] Before = before, After = after;
    }

    private static ChangeCase From(StructureChange change)
    {
        if (change.Kind != StructureChangeKind.Modified)
            return change.Kind switch
            {
                StructureChangeKind.Added => new Added((int)change.Path[1].Key!),
                StructureChangeKind.Removed => new Removed((int)change.Path[1].Key!),
                StructureChangeKind.Reordered => new Reordered(
                    change.BeforeOrder.Cast<int>().ToArray(), change.AfterOrder.Cast<int>().ToArray()),
                _ => throw new NotSupportedException()
            };

        var before = change.Before!;
        var after = change.After!;
        if (before.ValueType == typeof(decimal)) return new Modified<decimal>((decimal)before.Value!, (decimal)after.Value!);
        if (before.ValueType == typeof(int)) return new Modified<int>((int)before.Value!, (int)after.Value!);
        if (before.ValueType == typeof(int?)) return new Modified<int?>((int?)before.Value, (int?)after.Value);
        throw new NotSupportedException();
    }

    internal static IEnumerable<ChangeCase> Adapt(IEnumerable<StructureChange> changes)
    {
        foreach (var change in changes) yield return From(change);
    }
}

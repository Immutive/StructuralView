using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>訪問中のグループが、どの規則で子を照合するかを示します。</summary>
public enum StructureGroupKind
{
    /// <summary>名前付きメンバー。</summary>
    Object,
    /// <summary>位置で照合する列。</summary>
    Sequence,
    /// <summary>キーと残存キーの相対順で照合する列。</summary>
    KeyedSequence,
    /// <summary>キーで照合する辞書。</summary>
    Map,
    /// <summary>値の等価性で照合する集合。</summary>
    Set
}

/// <summary>通知中だけ参照する位置です。保存するときに ToPath を呼びます。</summary>
public readonly ref struct StructureVisitPath
{
    private readonly E.VisitPath inner;
    internal StructureVisitPath(E.VisitPath inner) => this.inner = inner;

    /// <summary>末端の位置です。ルートでは null です。</summary>
    public StructurePathSegment? LastSegment => inner.LastSegment is { } last ? new(last) : null;

    /// <summary>訪問終了後も保持できる位置を取得します。</summary>
    public StructurePath ToPath() => new(inner.ToStructurePath());
}

/// <summary>宣言型を保った値を一回の走査で受け取ります。false で停止します。</summary>
public interface IStructureValueVisitor
{
    /// <summary>子を読む前に通知します。空のグループも含みます。</summary>
    bool Enter(in StructureVisitPath path, StructureGroupKind kind) => true;

    /// <summary>宣言型の単一値を受け取ります。null も値の一つです。</summary>
    bool Value<TValue>(in StructureVisitPath path, TValue value);

    /// <summary>すべての子の処理を完了したグループを通知します。</summary>
    bool Leave(in StructureVisitPath path, StructureGroupKind kind) => true;
}

/// <summary>値の変更は宣言型のまま、構造上の変更は変更情報として受け取ります。</summary>
public interface IStructureChangeVisitor
{
    /// <summary>同じ宣言型の値の変更を受け取ります。</summary>
    bool Modified<TValue>(in StructureVisitPath path, TValue before, TValue after);

    /// <summary>追加、削除、並べ替え、宣言型や構造境界の変更を受け取ります。</summary>
    bool Structural(StructureChange change);
}

public sealed partial class StructureSchema<T>
{
    /// <summary>値を一回走査します。全件を処理すると true、受け手が停止すると false です。</summary>
    /// <remarks>値を再利用する場合は Read を使用します。停止や例外までに受け取った通知は取り消しません。</remarks>
    public bool VisitValues<TVisitor>(T input, TVisitor visitor) where TVisitor : class, IStructureValueVisitor
    {
        ArgumentNullException.ThrowIfNull(visitor);
        return E.StructureVisits.Walk(InspectCore(input), E.StructurePath.Root, new ValueVisitorBridge<TVisitor>(visitor));
    }

    /// <summary>構造体の受け手を走査ごとにコピーし、停止や例外の場合も終了時に書き戻します。</summary>
    public bool VisitValues<TVisitor>(T input, ref TVisitor visitor) where TVisitor : struct, IStructureValueVisitor
    {
        var bridge = new ValueVisitorBridge<TVisitor>(visitor);
        try { return E.StructureVisits.Walk(InspectCore(input), E.StructurePath.Root, bridge); }
        finally { visitor = bridge.Sink; }
    }

    /// <summary>差分を比較順に処理します。全件で true、受け手が停止すると false です。</summary>
    public bool VisitChanges<TVisitor>(T before, T after, TVisitor visitor) where TVisitor : class, IStructureChangeVisitor
    {
        ArgumentNullException.ThrowIfNull(visitor);
        var comparison = CompareCore(before, after);
        return comparison.Visit(new ChangeVisitorBridge<TVisitor>(visitor, comparison));
    }

    /// <summary>構造体の受け手を比較ごとにコピーし、停止や例外の場合も終了時に書き戻します。</summary>
    public bool VisitChanges<TVisitor>(T before, T after, ref TVisitor visitor) where TVisitor : struct, IStructureChangeVisitor
    {
        var comparison = CompareCore(before, after);
        var bridge = new ChangeVisitorBridge<TVisitor>(visitor, comparison);
        try { return comparison.Visit(bridge); }
        finally { visitor = bridge.Sink; }
    }
}

internal sealed class ValueVisitorBridge<TVisitor>(TVisitor sink) : E.IValueVisitor
    where TVisitor : IStructureValueVisitor
{
    internal TVisitor Sink = sink;
    public int VisitArray<T>(StructureGeneratedRows<T> loop, T[] rows, E.StructurePath path, E.MemberLayout layout)
        => loop.RunValues(rows, path, layout, ref Sink);
    public bool Enter(in E.VisitPath path, E.GroupKind kind) => Sink.Enter(new(path), (StructureGroupKind)kind);
    public bool Leave(in E.VisitPath path, E.GroupKind kind) => Sink.Leave(new(path), (StructureGroupKind)kind);
    public bool Value<TValue>(in E.VisitPath path, TValue value) => Sink.Value(new(path), value);
}

internal sealed class ChangeVisitorBridge<TVisitor>(TVisitor sink, E.Comparison comparison) : E.IChangeVisitor
    where TVisitor : IStructureChangeVisitor
{
    internal TVisitor Sink = sink;
    public int VisitArray<T>(StructureGeneratedRows<T> loop, T[] before, T[] after, int count, E.StructurePath path, E.MemberLayout layout)
        => loop.RunChanges(before, after, count, path, layout, ref Sink);
    public bool Modified<TValue>(in E.VisitPath path, TValue before, TValue after) => Sink.Modified(new(path), before, after);
    public bool Structural(E.Change change) => Sink.Structural(new(change, comparison));
}

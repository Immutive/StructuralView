namespace Immutive.StructuralView.Engine;

/// <summary>通知中に参照できる位置。保存するときだけ ToStructurePath を呼びます。</summary>
internal readonly ref struct VisitPath
{
    private readonly StructurePath? prefix;
    private readonly int? index;
    private readonly IKeySlots? keys;
    private readonly PathSegment.Member? member;
    internal VisitPath(StructurePath path) => prefix = path;
    internal VisitPath(StructurePath parent, int position, IKeySlots? identity)
        => (prefix, index, keys) = (parent, position, identity);
    private VisitPath(VisitPath row, PathSegment.Member name)
        => (prefix, index, keys, member) = (row.prefix, row.index, row.keys, name);
    internal VisitPath Field(PathSegment.Member name) => new(this, name);
    private PathSegment Row => keys is null ? new PathSegment.Index(index!.Value) : keys.KeyAt(index!.Value);

    /// <summary>末端の要素。ルートは null。</summary>
    public PathSegment? LastSegment => (PathSegment?)member ?? (index.HasValue ? Row : prefix?.LastSegment);

    /// <summary>この位置の比較用パスを取得します。</summary>
    public StructurePath ToStructurePath()
    {
        var path = prefix ?? StructurePath.Root;
        if (index.HasValue) path = path.Append(Row);
        return member is null ? path : path.Append(member);
    }
}

/// <summary>値を構造順に受け取ります。false で直ちに終了し、以後の通知はありません。</summary>
internal interface IValueVisitor
{
    int VisitArray<T>(StructureGeneratedRows<T> loop, T[] rows, StructurePath path, MemberLayout layout) => 0;
    /// <summary>子を読む前に通知します。空のグループも含みます。</summary>
    bool Enter(in VisitPath path, GroupKind kind) => true;
    /// <summary>宣言型の単一値を受け取ります。null も値の一つです。</summary>
    bool Value<T>(in VisitPath path, T value);
    /// <summary>すべての子を読み終えた時点で通知します。</summary>
    bool Leave(in VisitPath path, GroupKind kind) => true;
}

/// <summary>差分を比較順に受け取ります。false で直ちに終了します。</summary>
internal interface IChangeVisitor
{
    int VisitArray<T>(StructureGeneratedRows<T> loop, T[] before, T[] after, int count, StructurePath path, MemberLayout layout) => 0;
    /// <summary>同じ宣言型の単一値の変更。</summary>
    bool Modified<T>(in VisitPath path, T before, T after);
    /// <summary>追加、削除、並べ替え、構造境界や宣言型の変更。</summary>
    bool Structural(Change change);
}

/// <summary>1 回の呼び出しで結果を消費します。受け取り済みの通知はエラー時にも取り消しません。</summary>
internal static class StructureVisits
{
    internal static bool Walk(StructureNode node, StructurePath path, IValueVisitor visitor)
    {
        var location = new VisitPath(path);
        if (node is StructureNode.Scalar scalar)
            return scalar.Policy.Visit(visitor, location, scalar.Value);
        var group = (StructureNode.Group)node;
        if (!visitor.Enter(location, group.Kind)) return false;
        if (group.TypedRows is IVisitRows rows)
        {
            if (!rows.Visit(group, path, visitor)) return false;
        }
        else
        {
            foreach (var child in group.Children)
                if (!Walk(child, path.Append(child.Segment), visitor)) return false;
        }
        return visitor.Leave(location, group.Kind);
    }

    internal static bool Notify(Change change, IChangeVisitor visitor)
    {
        if (change is Change.Modified { Before: StructureNode.Scalar a, After: StructureNode.Scalar b }
            && a.DeclaredType == b.DeclaredType)
            return a.Policy.Visit(visitor, new VisitPath(change.Path), a.Value, b.Value);
        return visitor.Structural(change);
    }
}

internal interface IVisitRows
{
    bool Visit(StructureNode.Group group, StructurePath path, IValueVisitor visitor);
}

internal interface IVisitChanges
{
    int VisitPrefix(IChangeVisitor visitor) => 0;
    // A null result delegates only this row to the existing alignment.
    bool? TryVisit(int index, IChangeVisitor visitor);
}

internal interface IVisitColumn<in T> : ITypedColumn
{
    bool Visit(T row, int index, in VisitPath path, IValueVisitor visitor);
    bool Compare(T x, int left, ITypedColumn rightColumn, T y, int right, in VisitPath path, IChangeVisitor visitor);
}

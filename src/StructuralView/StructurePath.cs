using System.Collections;
using System.Globalization;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>実データの位置。表示名と独立し、キーの比較規則を保持します。</summary>
public sealed class StructurePath : IEquatable<StructurePath>, IReadOnlyList<StructurePathSegment>
{
    internal E.StructurePath Inner { get; }
    private StructurePathSegment[]? segments;
    private StructurePathSegment[] Segments => Volatile.Read(ref segments) ??
        LazyInitializer.EnsureInitialized(ref segments, CreateSegments);

    private StructurePathSegment[] CreateSegments()
        => Inner.Select(static segment => new StructurePathSegment(segment)).ToArray();

    internal StructurePath(E.StructurePath inner) => Inner = inner;

    /// <summary>ルートの位置です。</summary>
    public static StructurePath Root { get; } = new(E.StructurePath.Root);
    /// <summary>経路要素数です。</summary>
    public int Count => Inner.Count;
    /// <summary>ルートからの経路要素です。</summary>
    public StructurePathSegment this[int index] => Segments[index];
    /// <summary>ルートならtrueです。</summary>
    public bool IsRoot => Inner.IsRoot;
    /// <summary>親の位置です。ルートではnullです。</summary>
    public StructurePath? Parent => Inner.Parent is { } parent ? new(parent) : null;
    /// <summary>指定位置の配下か判定します。</summary>
    public bool StartsWith(StructurePath ancestor)
    {
        ArgumentNullException.ThrowIfNull(ancestor);
        return Inner.StartsWith(ancestor.Inner);
    }
    /// <inheritdoc/>
    public bool Equals(StructurePath? other) => other is not null && Inner.Equals(other.Inner);
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is StructurePath path && Equals(path);
    /// <inheritdoc/>
    public override int GetHashCode() => Inner.GetHashCode();
    /// <summary>確認用の文字列を返します。保存・同一性判定には使用しません。</summary>
    public override string ToString() => "$" + string.Concat(Inner.Select(segment => segment switch
    {
        E.PathSegment.Member member => "." + member.Id,
        E.PathSegment.Index index => "[" + index.Position.ToString(CultureInfo.InvariantCulture) + "]",
        E.PathSegment.Key key => "[" + Convert.ToString(key.Value, CultureInfo.InvariantCulture) + "]",
        _ => ""
    }));
    /// <inheritdoc/>
    public IEnumerator<StructurePathSegment> GetEnumerator() => ((IEnumerable<StructurePathSegment>)Segments).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>位置を構成する要素の種類です。</summary>
public enum StructurePathSegmentKind
{
    /// <summary>名前付きメンバー。</summary>
    Member,
    /// <summary>位置で照合する要素。</summary>
    Index,
    /// <summary>キーで照合する要素。</summary>
    Key
}

/// <summary>型を保ったメンバー、位置、キーの情報です。</summary>
public sealed class StructurePathSegment
{
    internal StructurePathSegment(E.PathSegment segment)
    {
        Kind = segment switch
        {
            E.PathSegment.Member => StructurePathSegmentKind.Member,
            E.PathSegment.Index => StructurePathSegmentKind.Index,
            E.PathSegment.Key => StructurePathSegmentKind.Key,
            _ => throw new ArgumentException("A path cannot contain the root.", nameof(segment))
        };
        MemberId = (segment as E.PathSegment.Member)?.Id;
        Index = (segment as E.PathSegment.Index)?.Position;
        Key = (segment as E.PathSegment.Key)?.Value;
        KeyType = (segment as E.PathSegment.Key)?.KeyType;
    }
    /// <summary>要素の種類です。</summary>
    public StructurePathSegmentKind Kind { get; }
    /// <summary>メンバーの安定した識別子です。</summary>
    public string? MemberId { get; }
    /// <summary>0から始まる元の位置です。</summary>
    public int? Index { get; }
    /// <summary>元のキー値です。</summary>
    public object? Key { get; }
    /// <summary>キーの宣言型です。</summary>
    public Type? KeyType { get; }
}

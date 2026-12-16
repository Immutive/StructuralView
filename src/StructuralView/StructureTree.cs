using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>取得したノードの種類です。</summary>
public enum StructureNodeKind
{
    /// <summary>一つの値。</summary>
    Scalar,
    /// <summary>オブジェクトまたは繰り返し。</summary>
    Group
}

/// <summary>選択した項目への到達状態です。</summary>
public enum StructureValueStatus
{
    /// <summary>項目に到達しました。値自体がnullの場合を含みます。</summary>
    Present,
    /// <summary>指定された要素がありません。</summary>
    Missing,
    /// <summary>途中の親オブジェクトまたは繰り返しがnullです。</summary>
    NullAncestor
}

/// <summary>必要なときに子を取得する読み取り専用ノードです。</summary>
public sealed class StructureNode
{
    internal E.StructureNode Inner { get; }
    private readonly Lazy<StructurePath>? deferred;
    private readonly StructurePath? path;
    internal StructureNode(E.StructureNode inner, E.StructurePath path)
        : this(inner, new StructurePath(path)) { }

    internal StructureNode(E.StructureNode inner, Func<E.StructurePath> locate)
        : this(inner, new Lazy<StructurePath>(() => new(locate()))) { }

    internal StructureNode(E.StructureNode inner, Lazy<StructurePath> path) : this(inner) => deferred = path;
    internal StructureNode(E.StructureNode inner, StructurePath path) : this(inner) => this.path = path;

    private StructureNode(E.StructureNode inner)
    {
        Inner = inner;
        Children = inner is E.StructureNode.Group group ? new ChildList(group, () => Path.Inner) : Array.Empty<StructureNode>();
    }
    /// <summary>ノードの種類です。</summary>
    public StructureNodeKind Kind => Inner is E.StructureNode.Scalar ? StructureNodeKind.Scalar : StructureNodeKind.Group;
    /// <summary>値またはグループの宣言型です。</summary>
    public Type? ValueType => Inner switch
    {
        E.StructureNode.Scalar scalar => scalar.DeclaredType,
        E.StructureNode.Group group => group.DeclaredType,
        _ => null
    };
    /// <summary>単一値です。グループに対する呼び出しは拒否します。</summary>
    public object? Value => Inner is E.StructureNode.Scalar scalar ? scalar.Value
        : throw new InvalidOperationException("A group has no scalar value.");
    /// <summary>比較用の位置です。表示順序や翻訳から独立しています。</summary>
    public StructurePath Path => path ?? deferred!.Value;
    /// <summary>必要な子だけを評価する読み取り専用リストです。</summary>
    public IReadOnlyList<StructureNode> Children { get; }
    /// <summary>指定した言語の既定表示名を取得します。</summary>
    public string GetDisplayName(CultureInfo uiCulture)
    {
        ArgumentNullException.ThrowIfNull(uiCulture);
        return E.ProjectionPresentation.GetDisplayName(Inner.Segment, new(CultureInfo.CurrentCulture, uiCulture));
    }

    private sealed class ChildList(E.StructureNode.Group group, Func<E.StructurePath> path) : IReadOnlyList<StructureNode>
    {
        private readonly ConcurrentDictionary<int, Lazy<StructureNode>> cache = new();
        public int Count => group.Children.Count;
        public StructureNode this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return cache.GetOrAdd(index, static (i, owner) => owner.Defer(i), this).Value;
            }
        }
        private Lazy<StructureNode> Defer(int index) => new(() =>
        {
            var child = group.Children[index];
            return new(child, () => path().Append(child.Segment));
        });
        public IEnumerator<StructureNode> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return this[i];
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

/// <summary>項目の取得結果です。欠損と、取得できたnullを区別します。</summary>
public sealed class StructureValue
{
    private readonly E.StructurePath location;
    private readonly E.StructureNode.Scalar? scalar;
    private readonly int selectionIndex;
    private StructurePath? path;
    private StructureNode? node;
    internal StructureValue(StructureValueStatus status, E.StructurePath path, E.StructureNode.Scalar? scalar, int selectionIndex = -1)
        => (Status, location, this.scalar, this.selectionIndex) = (status, path, scalar, selectionIndex);
    /// <summary>到達状態です。</summary>
    public StructureValueStatus Status { get; }
    /// <summary>この値に対応する指定の 0 始まりの位置です。選択せずに全体を取得した場合は null です。</summary>
    public int? SelectionIndex => selectionIndex < 0 ? null : selectionIndex;
    /// <summary>到達した位置です。指定された要素がない場合は、親の繰り返しまでの位置です。</summary>
    public StructurePath Path => LazyInitializer.EnsureInitialized(ref path, () => new(location));
    /// <summary>取得成功時のノードです。</summary>
    public StructureNode? Node => scalar is null ? null : LazyInitializer.EnsureInitialized(ref node, () => new(scalar, location));
    /// <summary>取得成功時の値です。成功判定にはStatusを使います。</summary>
    public object? Value => scalar?.Value;
    /// <summary>取得成功時の値の宣言型です。</summary>
    public Type? ValueType => scalar?.DeclaredType;
}

/// <summary>一つの入力から読み取る値のツリーです。ノードの探索、値の列挙、出力で取得済みの値を共有します。</summary>
public sealed partial class StructureTree
{
    private readonly Lazy<E.StructureNode> root;
    private StructureNode? publicRoot;
    private readonly IEnumerable<StructureValue>? selectedValues;
    private readonly E.PresentationConfiguration? presentation;
    internal object? ReadOrigin { get; init; }
    internal E.StructureNode Materialize() => root.Value;

    internal StructureTree(Func<E.StructureNode> evaluate, IEnumerable<(int SelectionIndex, E.CatalogResult Result)>? values = null,
        E.PresentationConfiguration? presentation = null)
    {
        this.presentation = presentation;
        root = new(evaluate);
        selectedValues = values?.Select(static entry =>
        {
            var result = entry.Result;
            var status = result.Status switch
            {
                E.CatalogStatus.Present when result.Node is E.StructureNode.Scalar => StructureValueStatus.Present,
                E.CatalogStatus.Missing => StructureValueStatus.Missing,
                E.CatalogStatus.NullAncestor => StructureValueStatus.NullAncestor,
                _ => throw new InvalidOperationException("Invalid field result.")
            };
            return new StructureValue(status, result.Path, (E.StructureNode.Scalar?)result.Node, entry.SelectionIndex);
        });
    }
    private StructureNode CreateRoot() => new(root.Value, E.StructurePath.Root);

    /// <summary>取得したツリーのルートです。</summary>
    public StructureNode Root => Volatile.Read(ref publicRoot)
        ?? LazyInitializer.EnsureInitialized(ref publicRoot, CreateRoot);

    /// <summary>論理位置からこのツリーのノードを探します。値が null でもノードがあれば true を返します。</summary>
    /// <remarks>選択外の位置には到達できません。欠損した値の Path は到達できた親を指す場合があります。</remarks>
    public bool TryGetNode(StructurePath path, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out StructureNode? node)
    {
        ArgumentNullException.ThrowIfNull(path);
        var current = Root;
        var segments = new E.StructurePath.RootFirstSegments(path.Inner);
        for (int i = 0; i < path.Count; i++)
        {
            int index = current.Inner is E.StructureNode.Group group ? group.FindChild(segments[i]) : -1;
            if (index < 0)
            {
                node = null;
                return false;
            }
            current = current.Children[index];
        }
        node = current;
        return true;
    }

    /// <summary>選択順の値と到達状態です。比較の片側では左右のどちらかで条件を満たした要素を対象にします。全体取得ではツリー内の単一値を列挙します。</summary>
    public IEnumerable<StructureValue> Values => selectedValues ?? E.StructureNodeExtensions.EnumerateScalars(root.Value)
        .Select(entry => new StructureValue(StructureValueStatus.Present, entry.Path, entry.Scalar));
    /// <summary>取得済みの値を Markdown として返します。改行は LF です。</summary>
    public string RenderMarkdown(StructureStyle? style = null)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        WriteMarkdown(writer, style);
        return writer.ToString();
    }

    /// <summary>取得済みの値を Markdown として書き込みます。出力先の改行設定を使い、閉じません。</summary>
    public void WriteMarkdown(TextWriter writer, StructureStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Write(new E.MarkdownReportWriter(writer), style);
    }

    /// <summary>取得済みの値を HTML 断片として返します。改行は LF です。</summary>
    public string RenderHtml(StructureStyle? style = null)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        WriteHtml(writer, style);
        return writer.ToString();
    }

    /// <summary>取得済みの値を HTML 断片として書き込みます。出力先の改行設定を使い、閉じません。</summary>
    public void WriteHtml(TextWriter writer, StructureStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Write(new E.HtmlReportWriter(writer), style);
    }

    private void Write(E.ReportWriter writer, StructureStyle? style)
    {
        style ??= new();
        var projection = style.Projection();
        if (E.ProjectionTransform.Project(root.Value, projection) is { } projected)
            E.TableRenderer.Write(projected, writer, style.Context(), style.Configuration(presentation, columnRules: projection?.Rules));
    }
}

/// <summary>構造上の変更の種類です。</summary>
public enum StructureChangeKind
{
    /// <summary>項目または要素の追加。</summary>
    Added,
    /// <summary>項目または要素の削除。</summary>
    Removed,
    /// <summary>対応する値、構造境界または比較規則の変更。</summary>
    Modified,
    /// <summary>残存するキーの相対順序の変更。</summary>
    Reordered
}

/// <summary>一つの変更です。表示設定は変更分類に影響しません。</summary>
public sealed class StructureChange
{
    private readonly E.StructurePath location;
    private readonly E.StructureNode? left;
    private readonly E.StructureNode? right;
    private E.StructureNode? beforeRoot;
    private StructurePath? path;
    private StructureNode? before;
    private StructureNode? after;

    internal static StructureChangeKind KindOf(E.Change change) => change switch
    {
        E.Change.Added => StructureChangeKind.Added,
        E.Change.Removed => StructureChangeKind.Removed,
        E.Change.Modified => StructureChangeKind.Modified,
        E.Change.Reordered => StructureChangeKind.Reordered,
        _ => throw new InvalidOperationException("Unknown change kind.")
    };

    internal StructureChange(E.Change change, E.Comparison owner)
    {
        location = change.Path;
        Kind = KindOf(change);
        left = change switch { E.Change.Removed c => c.Before, E.Change.Modified c => c.Before, _ => null };
        right = change switch { E.Change.Added c => c.After, E.Change.Modified c => c.After, _ => null };
        // 論理位置は削除時には変更前、それ以外は変更後の実際の位置。
        // 変更前のキー表記が異なり得る場合だけ、復元に必要なツリーを保持する。
        if (change is E.Change.Modified && HasKey(location)) beforeRoot = owner.Before;
        BeforeOrder = change is E.Change.Reordered order ? Array.AsReadOnly(order.BeforeOrder.Select(k => k.Value).ToArray()) : Array.Empty<object?>();
        AfterOrder = change is E.Change.Reordered reordered ? Array.AsReadOnly(reordered.AfterOrder.Select(k => k.Value).ToArray()) : Array.Empty<object?>();
    }

    private static bool HasKey(E.StructurePath location)
    {
        for (var p = location; !p.IsRoot; p = p.Parent!)
            if (p.LastSegment is E.PathSegment.Key) return true;
        return false;
    }

    private static T Publish<T>(ref T? slot, T value) where T : class
        => Interlocked.CompareExchange(ref slot, value, null) ?? value;

    private StructureNode CreateBefore(E.StructureNode node)
    {
        var root = Volatile.Read(ref beforeRoot);
        var result = Publish(ref before, root is null
            ? new StructureNode(node, Path) : new StructureNode(node, Locate(root, location)));
        // 公開したノードが位置を解決した後は、元のツリーを保持しない。
        if (root is not null) Volatile.Write(ref beforeRoot, null);
        return result;
    }

    private static Lazy<StructurePath> Locate(E.StructureNode root, E.StructurePath logical)
        => new(() => new(ActualPath(root, logical)));

    private static E.StructurePath ActualPath(E.StructureNode root, E.StructurePath logical)
        => E.StructureNodeExtensions.TryGetNode(root, logical, out _, resolvePath: true, out var actual)
            ? actual : throw new InvalidOperationException("A change path is absent from its source tree.");
    /// <summary>変更の種類です。</summary>
    public StructureChangeKind Kind { get; }
    /// <summary>照合に用いた論理位置です。</summary>
    public StructurePath Path => Volatile.Read(ref path) ?? Publish(ref path, new StructurePath(location));
    /// <summary>変更前のノードです。追加・並べ替えではnullです。</summary>
    public StructureNode? Before => left is null ? null : Volatile.Read(ref before) ?? CreateBefore(left);
    /// <summary>変更後のノードです。削除・並べ替えではnullです。</summary>
    public StructureNode? After => right is null ? null : Volatile.Read(ref after)
        ?? Publish(ref after, new StructureNode(right, Path));
    /// <summary>並べ替え前の残存キー順序です。それ以外は空です。</summary>
    public IReadOnlyList<object?> BeforeOrder { get; }
    /// <summary>並べ替え後の残存キー順序です。それ以外は空です。</summary>
    public IReadOnlyList<object?> AfterOrder { get; }
}

/// <summary>左右の評価結果と遅延取得する差分です。同じインスタンスから表示・集計を行います。</summary>
public sealed partial class StructureComparison
{
    private readonly E.Comparison inner;
    private StructureTree? before;
    private StructureTree? after;
    private ChangeCache? changes;
    private readonly E.PresentationConfiguration? presentation;
    private readonly Func<bool, IEnumerable<(int SelectionIndex, E.CatalogResult Result)>>? selectedValues;
    internal StructureComparison(E.Comparison comparison, E.PresentationConfiguration? presentation = null,
        Func<bool, IEnumerable<(int SelectionIndex, E.CatalogResult Result)>>? selectedValues = null)
    {
        inner = comparison;
        this.presentation = presentation;
        this.selectedValues = selectedValues;
    }
    private StructureTree CreateBefore()
    {
        var comparison = inner;
        return new(() => comparison.Before, selectedValues?.Invoke(true), presentation);
    }
    private StructureTree CreateAfter()
    {
        var comparison = inner;
        return new(() => comparison.After, selectedValues?.Invoke(false), presentation);
    }
    private ChangeCache CreateChanges() => new(inner);

    private sealed class ChangeCache(E.Comparison owner) : IEnumerable<StructureChange>
    {
        private readonly List<StructureChange> entries = [];
        private E.Comparison? pending = owner;

        public IEnumerator<StructureChange> GetEnumerator() => Volatile.Read(ref pending) is { } source
            ? Enumerate(source) : entries.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private IEnumerator<StructureChange> Enumerate(E.Comparison source)
        {
            // 比較順は固定。取得済みの範囲は並行列挙でも同じ変更を返す。
            // Getter の実行と呼び出し側への引き渡しはロックの外で行う。
            int index = 0;
            foreach (var change in source.StreamChanges())
            {
                StructureChange entry;
                lock (entries)
                {
                    if (index == entries.Count) entries.Add(new(change, source));
                    entry = entries[index++];
                }
                yield return entry;
            }
            // 最後まで列挙できた場合だけ、以後の読み取りからロックを省く。
            Volatile.Write(ref pending, null);
        }
    }
    /// <summary>比較に使った変更前の値のツリーです。</summary>
    public StructureTree Before => Volatile.Read(ref before) ?? LazyInitializer.EnsureInitialized(ref before, CreateBefore);
    /// <summary>比較に使った変更後の値のツリーです。</summary>
    public StructureTree After => Volatile.Read(ref after) ?? LazyInitializer.EnsureInitialized(ref after, CreateAfter);
    /// <summary>最初の差分までを調べます。</summary>
    public bool HasChanges => inner.HasChanges;
    /// <summary>差分を遅延列挙し、取得済みの変更を再利用します。</summary>
    public IEnumerable<StructureChange> Changes => Volatile.Read(ref changes)
        ?? LazyInitializer.EnsureInitialized(ref changes, CreateChanges);
    /// <summary>取得済みの比較結果を Markdown として返します。改行は LF です。</summary>
    public string RenderMarkdown(StructureStyle? style = null)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        WriteMarkdown(writer, style);
        return writer.ToString();
    }

    /// <summary>取得済みの比較結果を Markdown として書き込みます。出力先の改行設定を使い、閉じません。</summary>
    public void WriteMarkdown(TextWriter writer, StructureStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Write(new E.MarkdownReportWriter(writer), style);
    }

    /// <summary>取得済みの比較結果を HTML 断片として返します。改行は LF です。</summary>
    public string RenderHtml(StructureStyle? style = null)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        WriteHtml(writer, style);
        return writer.ToString();
    }

    /// <summary>取得済みの比較結果を HTML 断片として書き込みます。出力先の改行設定を使い、閉じません。</summary>
    public void WriteHtml(TextWriter writer, StructureStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Write(new E.HtmlReportWriter(writer), style);
    }

    private void Write(E.ReportWriter writer, StructureStyle? style)
    {
        style ??= new();
        var projection = style.Projection();
        var projected = E.ProjectionTransform.Project(inner, projection, style.DifferencesOnly);
        E.TableRenderer.Write(projected, writer, style.Context(), style.Configuration(presentation, comparison: true, columnRules: projection?.Rules));
    }
}

public sealed partial class StructureSchema<T>
{
    // スキーマ全体をツリーの寿命まで保持せずに、取得元のインスタンスだけを識別する。
    private object? readIdentity;
    private object ReadIdentity => LazyInitializer.EnsureInitialized(ref readIdentity, static () => new object());

    /// <summary>一つの入力から値のツリーを作ります。各項目は必要なときに読み取ります。</summary>
    /// <remarks>結果を使い終えるまで入力を変更せず、Getterは副作用のない関数にしてください。</remarks>
    public StructureTree Read(T input)
    {
        var presentation = Presentation;
        if (PreparedSelection is not { } selected)
            return new(() => InspectCore(input), presentation: presentation) { ReadOrigin = ReadIdentity };
        var evaluation = selected.Evaluate(input);
        return new(evaluation.Root, evaluation.Results, presentation) { ReadOrigin = evaluation };
    }

    /// <summary>このスキーマの Read で得た二つの結果を比較します。未取得の値は必要になったときに読みます。</summary>
    /// <remarks>要素の選択条件に左右の一方でも一致すれば、両側を比較します。取得済みの値と失敗を再利用します。</remarks>
    /// <exception cref="ArgumentException">別のスキーマインスタンスから取得したツリー、または比較結果の片側を渡しました。</exception>
    public StructureComparison CompareTrees(StructureTree before, StructureTree after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (PreparedSelection is { } selected)
        {
            E.CatalogPlan<T>.Session Resolve(StructureTree tree, string argument)
                => tree.ReadOrigin is E.PreparedFieldSelection<T>.Evaluation evaluation && ReferenceEquals(evaluation.Selection, selected)
                    ? evaluation.Input : throw new ArgumentException("Expected a tree read with this selection.", argument);

            var comparison = selected.CompareSessions(Resolve(before, nameof(before)), Resolve(after, nameof(after)));
            return new(comparison.Comparison, Presentation, comparison.Values);
        }
        if (!ReferenceEquals(before.ReadOrigin, ReadIdentity))
            throw new ArgumentException("Expected a tree read with this schema.", nameof(before));
        if (!ReferenceEquals(after.ReadOrigin, ReadIdentity))
            throw new ArgumentException("Expected a tree read with this schema.", nameof(after));
        return new(new E.Comparison(before.Materialize, after.Materialize, ReferenceEquals(before, after)), Presentation);
    }

    /// <summary>同じ定義と選択で二つの入力を比較します。</summary>
    /// <remarks>要素の選択条件に左右の一方でも一致すれば、両側を比較します。</remarks>
    public StructureComparison Compare(T before, T after)
    {
        if (PreparedSelection is not { } selected) return new(CompareCore(before, after), Presentation);
        var evaluation = selected.EvaluateComparison(before, after);
        return new(evaluation.Comparison, Presentation, evaluation.Values);
    }
}

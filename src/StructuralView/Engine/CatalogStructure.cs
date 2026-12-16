using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Immutive.StructuralView.Engine;

/// <summary>カタログの構造情報です。アプリ側で保存し、新旧の違いを照合できます。</summary>
/// <remarks>利用者が与える型 ID の対応を版間で維持してください。入力や関数は含みません。</remarks>
internal sealed partial class CatalogStructure
{
    /// <summary>保存された構造から復元します。未知の版や不整合な参照を拒否します。</summary>
    public CatalogStructure(int version, CatalogId root, ImmutableArray<Source> sources, ImmutableArray<Contract> contracts)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (version is not (1 or 2)) throw new ArgumentException("Unknown catalog structure version.", nameof(version));
        Version = version;
        Root = root;
        Sources = sources;
        Contracts = contracts;
        Validate();
    }

    /// <summary>構造データの形式の版です。型への一括追加を含む場合は 2、それ以外は 1 です。</summary>
    public int Version { get; }
    /// <summary>基底カタログの識別子です。</summary>
    public CatalogId Root { get; }
    /// <summary>合成を構成するカタログごとの定義です。</summary>
    public ImmutableArray<Source> Sources { get; }

    /// <summary>単位または計算規則を明示した単一値の一覧です。</summary>
    public ImmutableArray<Contract> Contracts { get; }

    /// <summary>利用アプリが版をまたいで管理する項目ごとの単位と計算規則の識別子です。</summary>
    public sealed record Contract(FieldReference Reference, string? UnitId = null, string? CalculationId = null);

    /// <summary>合成する項目の定義です。先頭ノードが起点です。</summary>
    /// <remarks>通常の合成では Parent が null なら最上位です。型への一括追加では Parent は null で、
    /// AppliesTo のカタログ内の対象ノード番号を Parents に保存します。番号はこの構造データの中だけで有効です。</remarks>
    public sealed record Source(CatalogId Id, FieldReference? Parent, ImmutableArray<Node> Nodes,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CatalogId? AppliesTo = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<int>? Parents = null);

    /// <summary>グループ種別、格納型とキー型の ID、直下の項目を表します。単一値の Kind は null です。</summary>
    public sealed record Node(GroupKind? Kind, string? ValueTypeId, string? KeyTypeId, ImmutableArray<Edge> Children,
        int? ArrayRank = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? KeyPolicyId = null);

    /// <summary>自動 ID の一部分、任意の明示 ID、同じ定義内でのノード番号を表します。</summary>
    public sealed record Edge(string Segment, string? FixedId, int Target);

    /// <summary>項目を参照する経路の定義と、利用側が指定した単位・計算規則の ID です。</summary>
    public sealed record Field(FieldReference? Parent, FieldKind Kind, GroupKind? RepetitionKind,
        string? ValueTypeId, string? KeyTypeId, int? ArrayRank, string? UnitId, string? CalculationId, string? KeyPolicyId = null);

    /// <summary>項目ごとの構造の違いです。追加時の Before、削除時の After は null です。</summary>
    public sealed record Difference(FieldReference Reference, Field? Before, Field? After,
        FieldReference? Declaration = null);

    /// <summary>同じルートの新旧を照合し、項目の追加・削除・親・種類・型の違いを返します。</summary>
    /// <remarks>再帰や共有のある同じ定義の組について、配下の違いは最初の経路で一度だけ報告します。
    /// 型への一括追加では定義の違いを追加元のローカル名で、適用先の増減を選択用の経路付き ID で報告します。
    /// 通常項目と一括追加の定義を切り替えた場合、同じ参照でも削除と追加を別々に返します。
    /// 各変更の許容可否は利用側で判断してください。</remarks>
    public IReadOnlyList<Difference> CompareStructure(CatalogStructure after)
    {
        ArgumentNullException.ThrowIfNull(after);
        if (Root != after.Root) throw new ArgumentException("Different catalog roots.", nameof(after));
        var beforeById = Sources.ToDictionary(s => s.Id);
        var afterById = after.Sources.ToDictionary(s => s.Id);
        var oldContracts = Contracts.ToDictionary(c => c.Reference);
        var newContracts = after.Contracts.ToDictionary(c => c.Reference);
        var named = oldContracts.Keys.Union(newContracts.Keys).ToLookup(r => r.CatalogId);
        var oldPlacements = IndexPlacements(Sources);
        var newPlacements = IndexPlacements(after.Sources);
        var result = new List<Difference>();
        foreach (var id in beforeById.Keys.Union(afterById.Keys).OrderBy(c => c.Value, StringComparer.Ordinal))
        {
            var before = new Dictionary<FieldReference, Field>();
            var current = new Dictionary<FieldReference, Field>();
            var oldSource = beforeById.GetValueOrDefault(id);
            var newSource = afterById.GetValueOrDefault(id);
            // A selectable ID can be reused as a local rule name. Equal type,
            // parent and unit do not make the old selection restorable.
            bool changedRole = (oldSource?.AppliesTo is null) != (newSource?.AppliesTo is null);
            Collect(oldSource, newSource, before, current,
                oldPlacements.Contains(id) || newPlacements.Contains(id)
                    ? ComparePlacements(id, oldPlacements[id], newPlacements[id], oldContracts, newContracts, result)
                    : null);
            foreach (var reference in named[id])
            {
                // A contract can target a non-representative occurrence of a
                // shared or recursive node. Resolve that path on both sides.
                Apply(oldSource, before, reference, oldContracts.GetValueOrDefault(reference));
                Apply(newSource, current, reference, newContracts.GetValueOrDefault(reference));
            }
            foreach (var item in before.Keys.Union(current.Keys).OrderBy(r => r.FieldId.Value, StringComparer.Ordinal))
            {
                var left = before.GetValueOrDefault(item);
                var right = current.GetValueOrDefault(item);
                if (changedRole && left is not null && right is not null)
                {
                    result.Add(new(item, left, null));
                    result.Add(new(item, null, right));
                }
                else if (left != right) result.Add(new(item, left, right));
            }
        }
        return result.AsReadOnly();
    }

    private static Field Describe(Node node, FieldReference? parent)
    {
        var kind = node.Kind switch
        {
            null => FieldKind.Scalar,
            GroupKind.Object => FieldKind.Group,
            _ => FieldKind.Repeated
        };
        return new(parent, kind, kind == FieldKind.Repeated ? node.Kind : null,
            node.ValueTypeId, node.KeyTypeId, node.ArrayRank, null, null, node.KeyPolicyId);
    }

    private static void Apply(Source? source, Dictionary<FieldReference, Field> fields,
        FieldReference reference, Contract? contract)
    {
        if (source is null) return;
        if (!fields.TryGetValue(reference, out var field))
        {
            // Pinned IDs are unique, so Collect already visited all of them.
            var node = Automatic(source, reference.FieldId.Value, out var parent);
            if (node is null) return;
            field = Describe(node, parent);
        }
        fields[reference] = field with { UnitId = contract?.UnitId, CalculationId = contract?.CalculationId };
    }

    // Numbers are local to a single snapshot. Walk the product of both graphs by
    // segment. Join the resulting fields by actual ID, so pinned moves stay moves.
    private static void Collect(Source? a, Source? b, Dictionary<FieldReference, Field> oldFields,
        Dictionary<FieldReference, Field> newFields, VisitParent? visit)
    {
        var seen = new HashSet<(int?, int?)>();
        var queue = new Queue<(int? A, int? B, string Path, FieldReference? Left, FieldReference? Right)>();
        queue.Enqueue((a is null ? null : 0, b is null ? null : 0, "auto:",
            Start(a, oldFields), Start(b, newFields)));
        while (queue.TryDequeue(out var pair))
        {
            // Shared nodes can have different incoming paths. Check each before pruning.
            visit?.Invoke(pair.A, pair.B, pair.Path, pair.Left, pair.Right);
            if (!seen.Add((pair.A, pair.B))) continue;
            var left = pair.A is { } i ? a!.Nodes[i].Children : [];
            var right = pair.B is { } j ? b!.Nodes[j].Children : [];
            if (left.IsEmpty && right.IsEmpty) continue;
            var remaining = right.ToDictionary(e => e.Segment, StringComparer.Ordinal);
            foreach (var edge in left)
            {
                remaining.Remove(edge.Segment, out var next);
                Enqueue(edge, next);
            }
            foreach (var edge in remaining.Values) Enqueue(null, edge);

            void Enqueue(Edge? x, Edge? y)
            {
                string path = pair.Path + (pair.Path == "auto:" ? "" : "/") + (x ?? y!).Segment;
                var oldId = x is null ? null : Add(a!, oldFields, pair.Left, x.FixedId ?? path, x.Target);
                var newId = y is null ? null : Add(b!, newFields, pair.Right, y.FixedId ?? path, y.Target);
                queue.Enqueue((x?.Target, y?.Target, path, oldId, newId));
            }
        }

        static FieldReference? Start(Source? source, Dictionary<FieldReference, Field> fields) =>
            source is null || source.Nodes[0].Kind == GroupKind.Object ? source?.Parent :
                Add(source, fields, source.Parent, "auto:", 0);

        static FieldReference Add(Source source, Dictionary<FieldReference, Field> fields,
            FieldReference? parent, string name, int position)
        {
            var node = source.Nodes[position];
            var reference = new FieldReference(source.Id, new(name));
            fields.Add(reference, Describe(node, parent));
            return reference;
        }
    }
}

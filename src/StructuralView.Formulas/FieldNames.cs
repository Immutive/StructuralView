namespace Immutive.StructuralView.Formulas;

// UI ごとに、参照を許可した項目から作る検索用の索引。表示名を保存 ID と混ぜない。
internal readonly record struct Choice(string Id, string Label, string Path);

internal sealed class FieldNames
{
    private const int MaxCandidates = 20;
    private readonly object owner;
    private readonly Dictionary<string, Choice> byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Choice>> aliases = new(StringComparer.Ordinal);
    private readonly string[] ordered;

    internal FieldNames(object owner, IEnumerable<Choice> allowed)
    {
        this.owner = owner;
        foreach (var item in allowed)
        {
            byId.Add(item.Id, item);
            Add(item.Label, item);
            if (item.Path != item.Label) Add(item.Path, item);
        }
        ordered = aliases.Keys.Order(StringComparer.Ordinal).ToArray();

        void Add(string key, Choice item)
        {
            if (key.Length == 0) return;
            if (!aliases.TryGetValue(key, out var values)) aliases.Add(key, values = []);
            values.Add(item);
        }
    }

    internal void RequireOwner(object expected)
    {
        if (!ReferenceEquals(expected, owner)) throw new ArgumentException("Names from a different scope.");
    }

    internal static string Brackets(string text) => "[" + text.Replace("]", "]]") + "]";

    internal string Resolve(Reference reference)
    {
        if (reference.ExplicitId)
            return byId.ContainsKey(reference.Name) ? reference.Name :
                throw new FormulaException(Fault.UnknownField, reference.Offset);
        if (!aliases.TryGetValue(reference.Name, out var choices))
            throw new FormulaException(Fault.UnknownField, reference.Offset);
        if (choices.Count != 1)
            throw new FormulaException(Fault.Ambiguous, reference.Offset,
                choices.Take(MaxCandidates).Select(option => Token(option.Id)).ToArray());
        return choices[0].Id;
    }

    // 表示名の衝突時は経路を優先し、経路も同じなら明示した ID に戻す。
    internal string Token(string id)
    {
        var item = byId[id];
        if (aliases.TryGetValue(item.Label, out var labels) && labels.Count == 1) return Brackets(item.Label);
        if (aliases.TryGetValue(item.Path, out var paths) && paths.Count == 1) return Brackets(item.Path);
        return "@" + Brackets(id);
    }

    internal IEnumerable<Choice> Complete(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        int start = Array.BinarySearch(ordered, prefix, StringComparer.Ordinal);
        if (start < 0) start = ~start;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = start; i < ordered.Length && ordered[i].StartsWith(prefix, StringComparison.Ordinal); i++)
        {
            foreach (var item in aliases[ordered[i]])
            {
                if (!seen.Add(item.Id)) continue;
                yield return item;
                if (seen.Count == MaxCandidates) yield break;
            }
        }
    }
}

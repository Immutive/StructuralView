using System.Collections.Immutable;
using System.Globalization;
using Immutive.StructuralView;
using Immutive.StructuralView.Editing;

namespace EditingDomain;

[GenerateStructureSchema("catalog"), GenerateStructureEdits]
public sealed record Catalog(ImmutableArray<Article> Articles);
public sealed record Article([property: StructureSchemaKey] int Id, string Sku, int Units);

// The immutable ID identifies the row. Only the application can opt into renaming a business code.
// 行は不変の ID で照合する。業務コードの変更はアプリが明示的に許可する。
public sealed class CatalogEditor
{
    private readonly CatalogEditSession session;
    private readonly Dictionary<string, HashSet<int>> owners = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> duplicates = [];
    private readonly Dictionary<int, (EditField<string> Sku, EditField<int> Units)> bindings = [];
    private readonly List<int> ids = [];
    private int nextId;
    public IReadOnlyList<int> Ids => ids;
    public long Total { get; private set; }
    public bool AllowRename { get; set; }
    public bool Invalid => duplicates.Count != 0 || session.HasInvalidInput;
    public bool CanSave => !Invalid && session.HasChanges;

    public CatalogEditor(int count)
    {
        nextId = count;
        session = Catalog.StructureSchema.BeginEdit(new Catalog([.. Enumerable.Range(1, count)
            .Select(i => new Article(i, $"P{i:D5}", 1))]));
        Index();
    }

    private void Index()
    {
        bindings.Clear();
        owners.Clear();
        duplicates.Clear();
        ids.Clear();
        Total = 0;
        var rows = session.Fields.Articles;
        foreach (int id in rows.Keys())
        {
            var row = rows.ByKey(id);
            ids.Add(id);
            bindings.Add(id, (row.Sku, row.Units));
            Register(id, row.Sku.Value);
            Total += row.Units.Value;
        }
    }

    private void Register(int id, string sku)
    {
        if (!owners.TryGetValue(sku, out var group)) owners.Add(sku, group = []);
        group.Add(id);
        if (group.Count == 2) duplicates.UnionWith(group);
        if (group.Count > 2) duplicates.Add(id);
    }

    public bool Duplicate(int id) => duplicates.Contains(id);
    public string Sku(int id) => bindings[id].Sku.InvalidText ?? bindings[id].Sku.Value;
    public int ValidUnits(int id) => bindings[id].Units.Value;
    public string Units(int id) => bindings[id].Units.InvalidText ?? bindings[id].Units.Value.ToString(CultureInfo.InvariantCulture);
    public bool BadSku(int id) => Duplicate(id) || bindings[id].Sku.InvalidText != null;
    public bool BadUnits(int id) => bindings[id].Units.InvalidText != null;

    public void Rename(int id, string text)
    {
        if (!AllowRename || !bindings.TryGetValue(id, out var item)) return;
        var old = item.Sku.Value;
        if (!item.Sku.SetInput(text, s => (!string.IsNullOrWhiteSpace(s), s.Trim())) || old == item.Sku.Value) return;
        var previous = owners[old];
        previous.Remove(id);
        duplicates.Remove(id);
        if (previous.Count == 1) duplicates.Remove(previous.First());
        if (previous.Count == 0) owners.Remove(old);
        Register(id, item.Sku.Value);
    }

    public void SetUnits(int id, string text)
    {
        if (!bindings.TryGetValue(id, out var item)) return;
        int before = item.Units.Value;
        item.Units.SetInput(text, s => (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n), n));
        Total += (long)item.Units.Value - before;
    }

    public int Replace(int id)
    {
        if (!AllowRename || Invalid || !bindings.TryGetValue(id, out var item)) return id;
        var value = new Article(checked(++nextId), item.Sku.Value, 1);
        session.Batch(f =>
        {
            f.Articles.Remove(id);
            f.Articles.Add(value);
        });
        Index();
        return value.Id;
    }

    public string? Copy(IEnumerable<int> selection)
    {
        if (Invalid) return null;
        var keys = selection.ToArray();
        if (keys.Length == 0 || keys.Any(id => !bindings.ContainsKey(id))) return null;
        EditAccess Read() => new(EditMode.ReadOnly);
        return new EditRange(keys.Select(id => new[]
        {
            bindings[id].Sku.Bind(Read, v => v),
            bindings[id].Units.Bind(Read, v => v.ToString(CultureInfo.InvariantCulture))
        })).Copy();
    }

    public void Reset()
    {
        session.Revert();
        Index();
    }

    public async Task<bool> Save()
    {
        if (!CanSave) return false;
        bool saved = await session.CommitAsync((model, _) =>
            Task.FromResult<Catalog?>(model.Articles.Select(a => a.Sku).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                == model.Articles.Length ? model : null));
        if (saved) Index();
        return saved;
    }
}

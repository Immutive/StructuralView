using Immutive.StructuralView.Inputs;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using Immutive.StructuralView.Editing;

namespace Immutive.StructuralView.Blazor;

internal sealed record Item(EditMember Member, string Label, string Tab, string Panel, string? Table,
    string? Row, string Path, FieldStyle Style, EditorInput? Input, string? Display,
    string? Before, string? After, bool Changed, bool Nullable, bool Unset, Action? Clear, Action? Undo,
    Type? Kind, string? Error)
{
    internal string? TableAddress { get; init; }
    internal object? RowKey { get; init; }
    internal object? DetailState { get; init; }
    internal Item[]? Children { get; init; }
    internal EditAccess Access { get; init; }
    internal string? ParentAddress { get; init; }
    internal bool Invalid => Children?.Any(i => i.Invalid) == true || Input?.Invalid == true || Error != null;
    internal bool Pending => Changed || Invalid;
}

internal sealed class Projection<T, F> : IEditVisitor where T : class where F : IEditFields
{
    private readonly EditorLayout<T> layout;
    private readonly EditSession<T, F> session;
    private readonly CultureInfo language;
    private readonly CultureInfo culture;
    private readonly Dictionary<string, FieldStyle> styles = new();
    private readonly Dictionary<string, ElementReference> elements;
    private readonly string prefix;
    private string group = "";
    private EditMember? detail;
    private string? table;
    private string? row, tableAddress;
    private object? rowKey;
    private string trail = "";
    private Func<EditAccess> parent = () => new(EditMode.Editable);
    internal IReadOnlyList<EditProblem> Problems { get; }
    internal EditorIssues Issues { get; }
    private readonly EditorText text;
    private readonly Func<EditProblem, string>? translate;
    private string? Error(EditMember m) =>
        EditorIssues.Describe(Issues.AtVisibleField(m.Address), language, translate: translate) ?? layout.Error?.Invoke(m);
    private readonly string? selected;
    private readonly TablePages pages;
    private readonly bool changesOnly, allRows;
    internal Dictionary<string, (TablePages.Page Page, HashSet<object> Keys)> Windows { get; } = new();
    internal Dictionary<string, Dictionary<object, (int Rank, string? Group)>> Orders { get; } = new();
    internal List<string> Tabs { get; } = [];
    private void Register(string name)
    {
        if (!Tabs.Contains(name)) Tabs.Add(name);
    }
    internal List<Item> Items { get; } = [];
    internal List<string> Operations { get; } = [];
    internal bool CanCopyOperations { get; private set; } = true;
    internal bool Locked { get; private set; }
    internal string General => text.General;

    internal Projection(EditSession<T, F> session, EditorLayout<T> layout, string prefix,
        EditorText text, CultureInfo culture, Dictionary<string, ElementReference> elements,
        Func<EditProblem, string>? translate, string? selected, TablePages pages, bool changesOnly, bool allRows)
    {
        this.selected = selected;
        this.pages = pages;
        this.allRows = allRows;
        this.changesOnly = changesOnly;
        this.elements = elements;
        Problems = session.Problems;
        Issues = new(Problems);
        this.text = text;
        language = text.Language;
        this.translate = translate;
        (this.layout, this.session, this.prefix, this.culture) =
            (layout, session, prefix, culture);
        foreach (var entry in layout.Styles) styles[session.FieldId(entry.Selection)] = entry.Style;
        session.Fields.Visit(this);
    }

    private EditAccess Access(EditMember m) => layout.Access?.Invoke(m) ?? new(EditMode.Editable);
    private string Name(EditMember m) => layout.Translate?.Invoke(m, m.Label(language)) ?? m.Label(language);
    private FieldStyle Style(EditMember m) => styles.GetValueOrDefault(m.Id) ?? new();
    private string Tab(FieldStyle style) => detail != null ? table! : style.Tab ?? (table != null ? table : General);
    private string Panel(FieldStyle style) => style.Group ?? (layout.Flatten ? "" : group);
    private static string Join(string left, string right) => left.Length == 0 ? right : left + " / " + right;

    public void Field<V>(EditMember m, EditField<V> field, bool nullable)
    {
        var ancestor = parent;
        EditAccess Policy() => ancestor().Restrict(Access(m)).Restrict(new(session.IsSaving ? EditMode.Disabled : EditMode.Editable));
        var policy = Policy();
        if (field.IsChanged && !policy.CanEdit) Locked = true;
        if (!policy.Visible) return;
        var style = Style(m);
        string label = style.Label ?? Name(m);
        var converter = layout.Conversions.GetValueOrDefault(m.Id) as Conversion<V>;
        string Format(V value) => converter == null ? Scalar<V>.Format(value, culture) : converter.Format(value, culture);
        (bool, V) Parse(string value) => converter == null ? Scalar<V>.Parse(value, culture) : converter.Parse(value, culture);
        var cell = field.Bind(Policy, Format, converter != null || Scalar<V>.Supported ? Parse : null);
        if (!cell.Access.CanEdit && field.IsChanged) Locked = true;
        string? error = Error(m);
        var input = new EditorInput(new(elements, prefix + m.Address.Replace('/', '-'), label, cell, error));
        void Clear() { if (nullable && cell.Access.CanEdit) field.Set(default!); }
        void Undo() { if (cell.Access.CanEdit) field.Revert(); }
        string Exact(V value) => value is null ? "null" :
            value is string { Length: 0 } ? "\"\"" : Scalar<V>.Format(value, culture);
        Register(Tab(style));
        Items.Add(new(m, label, Tab(style), Panel(style), table, row, Join(trail, label), style, input, null,
            Exact(field.OriginalValue), Exact(field.Value), field.IsChanged, nullable,
            nullable && field.Value is null && field.InvalidText == null, Clear, Undo, Scalar<V>.Type, error) { DetailState = detail == null ? null : (field.Value, field.InvalidText),
                TableAddress = tableAddress, RowKey = rowKey, ParentAddress = detail?.Address });
    }

    public void Display<V>(EditMember m, Func<V> read)
    {
        var access = parent().Restrict(Access(m)).Restrict(new(EditMode.ReadOnly));
        if (!access.Visible) return;
        var style = Style(m);
        var label = style.Label ?? Name(m);
        string text;
        try { text = Scalar<V>.Format(read(), culture); }
        catch (ArgumentException) { text = "—"; }
        Register(Tab(style));
        Items.Add(new(m, label, Tab(style), Panel(style), table, row, Join(trail, label), style,
            null, text, null, null, false, false, false, null, null, null, Error(m)) { Access = access, TableAddress = tableAddress, RowKey = rowKey, ParentAddress = detail?.Address });
    }

    public void Group(EditMember m, IEditFields fields)
    {
        var column = table == null ? null : layout.GroupColumns.FirstOrDefault(c => c.Id == m.Id);
        var previous = (group, trail, parent);
        var start = Items.Count;
        if (column != null)
        {
            if (detail != null) throw new NotSupportedException("Nested group columns are not supported.");
            detail = m;
        }
        var ancestor = parent;
        parent = () => ancestor().Restrict(Access(m));
        group = Join(group, Name(m));
        trail = Join(trail, Name(m));
        fields.Visit(this);
        var access = column == null ? default : parent();
        (group, trail, parent) = previous;
        if (column == null) return;
        detail = null;
        var children = Items.GetRange(start, Items.Count - start).OrderBy(x => x.Style.Order).ToArray();
        Items.RemoveRange(start, children.Length);
        if (!access.Visible || children.Length == 0) return;
        string label = Name(m);
        var summary = column.Format(id => children.FirstOrDefault(x => x.Member.Id == id)?.Input?.Binding.Cell);
        Items.Add(new(m, label, table!, Panel(new()), table, row, Join(trail, label), new(), null, summary,
            null, null, children.Any(x => x.Changed), false, false, null, null, null, null)
            { TableAddress = tableAddress, RowKey = rowKey, Children = children, Access = access });
    }

    public void Table<K, V, R>(EditMember m, EditRows<K, V, R> rows, bool scalarRows)
        where K : notnull where R : IEditFields
    {
        if (detail != null) throw new NotSupportedException("A group column cannot contain another table.");
        var previous = (table, row, trail, parent, group, tableAddress, rowKey);
        var ancestor = parent;
        Func<EditAccess> policy = () => ancestor().Restrict(Access(m));
        var name = Name(m);
        table = Join(trail, name);
        tableAddress = m.Address;
        group = "";
        foreach (var delta in rows.Changes())
        {
            var key = delta.Key.ToString()!;
            var access = policy();
            if (!access.CanEdit || layout.ShowRow?.Invoke(m, key) == false) Locked = true;
            else
            {
                string op = delta.Operation switch
                {
                    RowOperation.Added => text.Added,
                    RowOperation.Removed => text.Removed,
                    _ => text.Moved
                };
                CanCopyOperations &= access.CanCopy;
                Operations.Add($"{table} [{key}] {op} {delta.Before + 1} → {delta.After + 1}");
            }
        }
        // Keep all authorized changes in review even when they leave the query.
        foreach (var view in layout.RowViews)
            if (view.Project(rows) is { } order)
                Orders.Add(m.Address, order.Select((r, i) => (r.Key, Rank: i, r.Group))
                    .ToDictionary(r => (object)r.Key, r => (r.Rank, r.Group)));
        // A hidden flat table needs only the fields that contribute to counters and review.
        // Arbitrary policy or validation callbacks may depend on unedited siblings.
        bool simple = scalarRows && rows.Count > 0 && layout.Access == null &&
            layout.ShowRow == null && layout.Error == null && Problems.Count == 0 &&
            !styles.Values.Any(s => s.Tab != null);
        bool sparse = simple && layout.Tabs && (selected ?? Tabs.FirstOrDefault()) is { } active &&
            active != table;
        if (sparse || (simple && changesOnly && layout.PageSize > 0))
        {
            Register(table);
            foreach (var pending in rows.PendingRows()) VisitRow(pending.Key, pending.Fields);
        }
        else if (simple && layout.PageSize > 0 && rows.Count > layout.PageSize &&
            !styles.Values.Any(s => s.Group != null))
        {
            // Preserve model order for review, and project pending rows exactly once.
            // 確認画面の順序を維持し、ページ外の変更・エラーも一度だけ集計する。
            var pending = rows.PendingRows().Select(x => x.Key).ToHashSet();
            var keys = rows.Keys();
            var ranks = allRows ? null : Orders.GetValueOrDefault(m.Address);
            int Rank(K key, int index) => ranks == null ? index :
                ranks.TryGetValue(key, out var match) ? match.Rank : -1;
            int reveal = -1;
            if (pages.Reveal is { } target && target.TableAddress == m.Address && target.RowKey is K wanted)
                for (int i = 0; i < keys.Count; i++)
                    if (EqualityComparer<K>.Default.Equals(keys[i], wanted)) { reveal = Rank(wanted, i); break; }
            var page = pages.Get(m.Address, "", layout.Tabs ? table : "", false, layout.PageSize,
                ranks?.Count ?? rows.Count, reveal);
            if (ranks?.Count == 0) Register(table);
            var shown = new HashSet<object>();
            Windows[m.Address] = (page, shown);
            for (int i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                int position = Rank(key, i);
                if (position >= page.Start && position - page.Start < page.Size) shown.Add(key);
                else if (!pending.Contains(key)) continue;
                VisitRow(key, rows.ByKey(key));
            }
        }
        else
        {
            foreach (var key in rows.Keys()) VisitRow(key, rows.ByKey(key));
        }
        (table, row, trail, parent, group, tableAddress, rowKey) = previous;

        void VisitRow(K key, R fields)
        {
            string caption = key.ToString()!;
            parent = () => layout.ShowRow?.Invoke(m, caption) == false ? default : policy();
            row = caption;
            rowKey = key;
            trail = $"{table} [{caption}]";
            fields.Visit(this);
        }
    }
}

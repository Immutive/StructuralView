using System.Globalization;
using Immutive.StructuralView.Editing;
using Immutive.StructuralView.Inputs;

#if WINFORMS
namespace Immutive.StructuralView.WinForms;
#else
namespace Immutive.StructuralView.Wpf;
#endif

/// <summary>Native session view. Create, update and dispose on the owning UI thread.</summary>
public sealed partial class StructureEditor
{
    private Action? unsubscribe;
    private bool updating;
    private string? writing;
    private readonly List<Line> lines = [];

    public static StructureEditor Create<T, F>(EditSession<T, F> session,
        Func<EditMember, EditAccess>? access = null, CultureInfo? culture = null)
        where T : class where F : IEditFields
    {
        ArgumentNullException.ThrowIfNull(session);
        var view = new StructureEditor();
        culture ??= CultureInfo.CurrentCulture;
        void RefreshView(object? sender, EventArgs args)
        {
            var visitor = new Visitor(access, culture, session.IsSaving, session.Problems);
            session.Fields.Visit(visitor);
            view.Render(visitor.Items);
        }
        RefreshView(null, EventArgs.Empty);
        session.Changed += RefreshView;
        view.unsubscribe = () => session.Changed -= RefreshView;
        return view;
    }

    /// <summary>Route a current diagnostic to a visible input. Hidden and disabled inputs are skipped.</summary>
    public bool TryReveal(EditProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        if (updating || unsubscribe == null) return false;
        var line = lines.FirstOrDefault(l => l.Entry.Matches(problem));
        if (line == null) return false;
        line.Reveal();
        return true;
    }

    private void Detach()
    {
        unsubscribe?.Invoke();
        unsubscribe = null;
    }

    internal static StructureEditor Detail() => new() { unsubscribe = () => { } };

    internal void Render(List<Entry> items)
    {
        updating = true;
        try
        {
            if (!lines.Select(x => x.Entry.Address).SequenceEqual(items.Select(x => x.Address)))
            {
                lines.Clear();
                foreach (var item in items) lines.Add(new(this, item));
                ReplaceLines();
            }
            for (int i = 0; i < items.Count; i++)
            {
                var line = lines[i];
                line.Entry = items[i];
                line.ShowValue(items[i].Address != writing);
            }
        }
        finally { updating = false; }
    }

    // Keep the active spelling (e.g. "1.") while projecting the typed value to other views.
    // 入力中の表記を保ちながら、別の画面には変換済みの値を通知する。
    private void Input(Line line, string text)
    {
        if (updating || unsubscribe == null || !lines.Contains(line) || line.Entry.Cell is not { } cell) return;
        if (!cell.Access.CanEdit) { RenderCurrent(line); return; }
        writing = line.Entry.Address;
        try { cell.Input(text); }
        finally { writing = null; }
    }

    private void RenderCurrent(Line line)
    {
        if (updating || unsubscribe == null || !lines.Contains(line)) return;
        updating = true;
        try { line.ShowValue(true); }
        finally { updating = false; }
    }

    private void Undo(Line line)
    {
        if (unsubscribe != null && lines.Contains(line) && line.Entry.Cell?.Access.CanEdit == true)
            line.Entry.Revert?.Invoke();
    }

    internal sealed record Entry(string Id, string Address, string Group, string Label, string Text, bool Boolean,
        EditCell? Cell, Action? Revert, EditAccess Access, string? Original, string? Error, string Undo)
    {
        internal CultureInfo Language { get; init; } = CultureInfo.InvariantCulture;
        internal bool Matches(EditProblem problem) =>
            Address == problem.Target && Error == problem.GetMessage(Language) && Access.Focusable && Cell?.Access.Focusable == true;
        internal bool TextValue { get; init; }
        internal Func<EditAccess>? DisplayAccess { get; init; }
        internal object? DetailState { get; init; }
        internal List<Entry>? Children { get; init; }
        internal string Caption => Label + (Original == null ? "" : " ✎") + (Error == null ? "" : " !");
        internal string Detail => string.Join(" · ", new[] { Original, Error }.Where(s => s != null));
    }

    internal sealed class Visitor(Func<EditMember, EditAccess>? access, CultureInfo culture,
        bool saving, IReadOnlyList<EditProblem> problems, string? tableId = null,
        IReadOnlyDictionary<string, Func<Func<string, EditCell?>, string>>? summaries = null, EditRowView? view = null) : IEditVisitor
    {
        internal List<Entry> Items { get; } = [];
        internal List<string?> Headings { get; } = [];
        internal List<Entry[]> Rows { get; } = [];
        private bool collecting;
        private bool Japanese => culture.TwoLetterISOLanguageName == "ja";
        private string group = "";
        private Func<EditAccess> parent = () => new(EditMode.Editable);
        private EditAccess Access(EditMember m) => access?.Invoke(m) ?? new(EditMode.Editable);
        private string Path(string name) => group.Length == 0 ? name : group + " / " + name;

        public void Field<V>(EditMember m, EditField<V> field, bool nullable)
        {
            if (tableId != null && !collecting) return;
            var ancestor = parent;
            EditAccess Policy() => ancestor().Restrict(Access(m)).Restrict(new(saving ? EditMode.Disabled : EditMode.Editable));
            var cell = field.Bind(Policy, v => Scalar<V>.Format(v, culture),
                Scalar<V>.Supported ? s => Scalar<V>.Parse(s, culture) : null);
            var rule = cell.Access;
            if (!rule.Visible) return;
            var error = cell.IsInvalid ? (Japanese ? "入力形式を確認してください" : "Invalid input") :
                problems.FirstOrDefault(p => p.Target == m.Address)?.GetMessage(culture);
            string? before = cell.IsChanged ? (Japanese ? "元の値 " : "Original ") +
                (field.OriginalValue is null ? "null" : Scalar<V>.Format(field.OriginalValue, culture)) : null;
            Items.Add(new(m.Id, m.Address, group, m.Label(culture), cell.Text!, typeof(V) == typeof(bool),
                cell, field.Revert, rule, before, error, Japanese ? "↺ 保存値に戻す" : "↺ Restore")
                { Language = culture, TextValue = typeof(V) == typeof(string), DetailState = insideGroup ? (field.Value, field.InvalidText) : null });
        }

        public void Display<V>(EditMember m, Func<V> read)
        {
            if (tableId != null && !collecting) return;
            var ancestor = parent;
            EditAccess Policy() => ancestor().Restrict(Access(m)).Restrict(new(EditMode.ReadOnly));
            var rule = Policy();
            if (!rule.Visible) return;
            string text;
            try { text = Scalar<V>.Format(read(), culture); }
            catch (ArgumentException) { text = "—"; }
            Items.Add(new(m.Id, m.Address, group, m.Label(culture), text, false, null, null, rule, null, null, "")
                { Language = culture, TextValue = typeof(V) == typeof(string), DisplayAccess = Policy });
        }

        public void Group(EditMember m, IEditFields fields)
        {
            if (!collecting || insideGroup) { Visit(m, m.Label(culture), fields); return; }
            if (summaries == null || !summaries.TryGetValue(m.Id, out var format))
                throw new NotSupportedException("Configure each group in the row as a column.");
            var policy = parent().Restrict(Access(m));
            if (!policy.Visible) return;
            int first = Items.Count;
            insideGroup = true;
            Visit(m, m.Label(culture), fields);
            insideGroup = false;
            var children = Items.GetRange(first, Items.Count - first);
            if (children.Count == 0) return;
            Items.RemoveRange(first, children.Count);
            var text = format(id => children.FirstOrDefault(c => c.Id == id)?.Cell);
            int changed = children.Count(x => x.Original != null);
            int errors = children.Count(x => x.Error != null);
            string? changes = changed == 0 ? null : $"✎ {changed}";
            string? issues = errors == 0 ? null : $"! {errors}";
            string caption = string.IsNullOrEmpty(text) ? m.Label(culture) : text;
            Items.Add(new(m.Id, m.Address, group, m.Label(culture),
                $"{caption} ↗ {changes} {issues}".TrimEnd(), false, null, null,
                saving ? new(EditMode.Disabled) : policy, changes, issues, "") { Children = children });
        }

        private bool insideGroup;

        private void Visit(EditMember m, string name, IEditFields fields)
        {
            var ancestor = parent;
            var previous = group;
            parent = () => ancestor().Restrict(Access(m));
            group = Path(name);
            fields.Visit(this);
            group = previous;
            parent = ancestor;
        }

        public void Table<K, T, F>(EditMember m, EditRows<K, T, F> rows, bool scalarRows)
            where K : notnull where F : IEditFields
        {
            if (tableId != null)
            {
                if (collecting) throw new NotSupportedException("Nested tables are not supported.");
                if (tableId != m.Id) return;
                if (!scalarRows && summaries == null) throw new NotSupportedException("A desktop grid requires flat rows.");
                if (!parent().Restrict(Access(m)).Visible) return;
                collecting = true;
                var order = view == null ? rows.Keys().Select(k => (k, (string?)null))
                    : view.Project(rows) ?? throw new ArgumentException("View belongs to another table.");
                foreach (var (key, heading) in order)
                {
                    Visit(m, "", rows.ByKey(key));
                    if (Items.Count != 0)
                    {
                        Rows.Add(Items.ToArray());
                        Headings.Add(heading);
                    }
                    Items.Clear();
                }
                collecting = false;
                return;
            }
            if (!parent().Restrict(Access(m)).Visible) return;
            foreach (var key in rows.Keys()) Visit(m, $"{m.Label(culture)} [{key}]", rows.ByKey(key));
        }
    }
}

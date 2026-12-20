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

    /// <summary>Bind a form on its UI thread with separate formatting, language and EditorLabels.* overrides. Dispose the view when finished.</summary>
    public static StructureEditor Create<T, F>(EditSession<T, F> session,
        Func<EditMember, EditAccess>? access = null, CultureInfo? culture = null,
        StructureLabels? labels = null, CultureInfo? language = null)
        where T : class where F : IEditFields
    {
        ArgumentNullException.ThrowIfNull(session);
        var view = new StructureEditor();
        culture ??= CultureInfo.CurrentCulture;
        var ui = new EditorText(language ?? culture, labels);
        void RefreshView(object? sender, EventArgs args)
        {
            var visitor = new Visitor(access, culture, ui, session.IsSaving, session.Problems);
            session.Fields.Visit(visitor);
            view.Render(visitor.Items);
            view.ShowSummary(visitor.Summary(session.HasInvalidInput));
        }
        RefreshView(null, EventArgs.Empty);
        session.Changed += RefreshView;
        view.unsubscribe = () => session.Changed -= RefreshView;
        return view;
    }

    /// <summary>Route a current diagnostic to a visible field. Hidden and disabled fields are skipped.</summary>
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
        internal IEnumerable<EditProblem> Diagnostics { get; init; } = [];
        internal string? Warning { get; init; }
        internal bool Matches(EditProblem problem) =>
            Address == problem.Target && Diagnostics.Contains(problem) && Access.Focusable &&
            (Cell?.Access ?? DisplayAccess?.Invoke())?.Focusable == true;
        internal bool TextValue { get; init; }
        internal Func<EditAccess>? DisplayAccess { get; init; }
        internal object? DetailState { get; init; }
        internal List<Entry>? Children { get; init; }
        internal string Caption => Label + (Original == null ? "" : " ✎") + (Error == null ? "" : " !");
        internal string Detail => string.Join(" · ", new[] { Original, Error, Warning }.Where(s => s != null));
    }

    internal sealed class Visitor(Func<EditMember, EditAccess>? access, CultureInfo culture,
        EditorText ui, bool saving, IReadOnlyList<EditProblem> problems, string? tableId = null,
        IReadOnlyDictionary<string, Func<Func<string, EditCell?>, string>>? summaries = null, EditRowView? view = null) : IEditVisitor
    {
        internal List<Entry> Items { get; } = [];
        internal List<string?> Headings { get; } = [];
        internal List<Entry[]> Rows { get; } = [];
        private bool collecting;
        private readonly EditorIssues issues = new(problems);
        internal string? Summary(bool invalidInput)
        {
            bool restricted = issues.Restricted || (invalidInput && !Items.Any(item => item.Cell?.IsInvalid == true));
            if (!issues.Global.Any()) return restricted ? ui.Restricted : null;
            var messages = issues.Global.Select(p => p.GetMessage(ui.Language));
            return string.Join(" · ", restricted ? messages.Append(ui.Restricted) : messages);
        }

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
            var diagnostics = issues.AtVisibleField(m.Address);
            var error = EditorIssues.Describe(diagnostics, ui.Language);
            if (cell.IsInvalid) error = error == null ? ui.InvalidInput : ui.InvalidInput + " · " + error;
            string? before = cell.IsChanged ? ui.OriginalPrefix +
                (field.OriginalValue is null ? "null" : Scalar<V>.Format(field.OriginalValue, culture)) : null;
            Items.Add(new(m.Id, m.Address, group, m.Label(ui.Language), cell.Text!, typeof(V) == typeof(bool),
                cell, field.Revert, rule, before, error, ui.Restore)
                { Diagnostics = diagnostics, Warning = EditorIssues.Describe(diagnostics, ui.Language, warnings: true),
                  TextValue = typeof(V) == typeof(string), DetailState = insideGroup ? (field.Value, field.InvalidText) : null });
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
            var diagnostics = issues.AtVisibleField(m.Address);
            Items.Add(new(m.Id, m.Address, group, m.Label(ui.Language), text, false, null, null, rule, null,
                EditorIssues.Describe(diagnostics, ui.Language), "")
                { Diagnostics = diagnostics, Warning = EditorIssues.Describe(diagnostics, ui.Language, warnings: true),
                  TextValue = typeof(V) == typeof(string), DisplayAccess = Policy });
        }

        public void Group(EditMember m, IEditFields fields)
        {
            if (!collecting || insideGroup) { Visit(m, m.Label(ui.Language), fields); return; }
            if (summaries == null || !summaries.TryGetValue(m.Id, out var format))
                throw new NotSupportedException("Configure each group in the row as a column.");
            var policy = parent().Restrict(Access(m));
            if (!policy.Visible) return;
            int first = Items.Count;
            insideGroup = true;
            Visit(m, m.Label(ui.Language), fields);
            insideGroup = false;
            var children = Items.GetRange(first, Items.Count - first);
            if (children.Count == 0) return;
            Items.RemoveRange(first, children.Count);
            var text = format(id => children.FirstOrDefault(c => c.Id == id)?.Cell);
            int changed = children.Count(x => x.Original != null);
            int errors = children.Count(x => x.Error != null);
            string? changes = changed == 0 ? null : $"✎ {changed}";
            string? issues = errors == 0 ? null : $"! {errors}";
            string caption = string.IsNullOrEmpty(text) ? m.Label(ui.Language) : text;
            Items.Add(new(m.Id, m.Address, group, m.Label(ui.Language),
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
            foreach (var key in rows.Keys()) Visit(m, $"{m.Label(ui.Language)} [{key}]", rows.ByKey(key));
        }
    }
}

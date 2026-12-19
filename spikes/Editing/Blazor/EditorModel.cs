using Microsoft.AspNetCore.Components;
using Immutive.StructuralView.Editing;

namespace Immutive.StructuralView.Blazor;

// The application owns persistence and supplies a fresh session only after acknowledgement.
public sealed record EditorModel(Func<Part[]> Describe, Func<bool> Changed, Action Reset,
    Func<string, bool, string> Label, Func<bool, Microsoft.AspNetCore.Components.MarkupString> Compare, Func<Task<SaveResult>> Save,
    IReadOnlyDictionary<string, Action> Add, Func<Cell, string, bool> Accept,
    Func<bool, IReadOnlyDictionary<string, string>>? Validate = null);

// The host can compose another view over the same selection and edit by bound cell.
public sealed record GridContext(Table Table, bool Japanese, Action ResetPage, Action<int,string,string> Set,
    Func<int,string,RenderFragment> Field);

public enum SaveResult { Failed, Saved, Conflict }
public sealed record FieldView(string Path, bool Changed, bool Invalid, RenderFragment Content)
{
    public string Label { get; init; } = "";
    public string? OriginalHint { get; init; }
}
public readonly record struct ColumnAccess(bool Read, bool Edit, bool Copy);

// The host owns the widget. Text can be invalid until the user finishes typing.
public sealed record EditorInput(string Path, string Label, string Text, bool Invalid,
    Func<string,bool> CanSubmit, EventCallback<string> Submit);

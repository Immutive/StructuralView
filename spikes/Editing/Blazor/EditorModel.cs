using Immutive.StructuralView.Editing;

namespace Immutive.StructuralView.Blazor;

// The application owns persistence and supplies a fresh session only after acknowledgement.
public sealed record EditorModel(Func<Part[]> Describe, Func<bool> Changed, Action Reset,
    Func<string, bool, string> Label, Func<bool, Microsoft.AspNetCore.Components.MarkupString> Compare, Func<Task<bool>> Save,
    IReadOnlyDictionary<string, Action> Add, Func<Cell, string, bool> Accept,
    Func<bool, IReadOnlyDictionary<string, string>>? Validate = null);

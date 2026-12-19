using System.Globalization;
using Immutive.StructuralView.Editing;
using Microsoft.AspNetCore.Components;

namespace Immutive.StructuralView.Blazor;

public delegate Task<T?> CommitEdit<T>(T value, CancellationToken token) where T : class;

public sealed record FieldStyle(string? Tab = null, string? Group = null, int Order = 0,
    string? Label = null, string? Hint = null, string? Placeholder = null,
    RenderFragment<EditorInput>? Template = null);

/// <summary>Presentation is keyed by schema placement. Row identity is provided separately.</summary>
public sealed class EditorLayout<T> where T : class
{
    /// <summary>Rows per table page. Zero (default) keeps all rows on one page.</summary>
    public int PageSize { get; init; }
    public IReadOnlyList<EditRowView> RowViews { get; init; } = [];
    public IReadOnlyList<EditGroupColumn<T>> GroupColumns { get; init; } = [];
    public int Columns { get; init; } = 1;
    public bool Tabs { get; init; } = true;
    public bool Flatten { get; init; }
    public string ChangedClass { get; init; } = "sv-changed";
    public string ChangedMark { get; init; } = "✎";
    public Func<EditMember, EditAccess>? Access { get; init; }
    public Func<EditMember, string, string>? Translate { get; init; }
    public Func<EditMember, string?>? Error { get; init; }
    public Func<EditMember, string, bool>? ShowRow { get; init; }
    internal List<(StructureSelection<T> Selection, FieldStyle Style)> Styles { get; } = [];
    internal Dictionary<string, object> Conversions { get; } = new(StringComparer.Ordinal);

    public EditorLayout<T> Field(StructureSelection<T> selection, FieldStyle style)
    {
        Styles.Add((selection, style));
        return this;
    }

    public EditorLayout<T> Convert<V>(EditField<V> example, Func<V, CultureInfo, string> format,
        Func<string, CultureInfo, (bool Success, V Value)> parse)
    {
        Conversions[example.Id] = new Conversion<V>(format, parse);
        return this;
    }
}

internal sealed record Conversion<V>(Func<V, CultureInfo, string> Format,
    Func<string, CultureInfo, (bool Success, V Value)> Parse);

/// <summary>Templates receive guarded input operations, without exposing the draft or a raw setter.</summary>
public sealed class EditorInput
{
    internal InputBinding Binding { get; }
    internal EditorInput(InputBinding binding) => Binding = binding;
    public ElementReference Element
    {
        get => Binding.Elements.GetValueOrDefault(Id);
        set => Binding.Elements[Id] = value;
    }
    public string Id => Binding.Id;
    public string Label => Binding.Label;
    public EditAccess Access => Binding.Cell.Access;
    public string? Text => Binding.Cell.Text;
    public bool Invalid => Binding.Cell.IsInvalid || Binding.Error != null;
    public bool Input(string text) => Binding.Cell.Input(text);
}

internal sealed record InputBinding(Dictionary<string, ElementReference> Elements, string Id, string Label, EditCell Cell, string? Error);

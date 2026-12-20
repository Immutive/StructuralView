namespace Immutive.StructuralView.Editing;

// Default-initialized access fails closed. Parent containers can only restrict their children.
/// <summary>Interaction permitted by a view.</summary>
public enum EditMode
{
    /// <summary>Do not display the value.</summary>
    Hidden,
    /// <summary>Show without focus or editing.</summary>
    Disabled,
    /// <summary>Allow focus but prohibit changes.</summary>
    ReadOnly,
    /// <summary>Allow input when a parser is available.</summary>
    Editable,
}

/// <summary>View permissions for one member. A default value hides the member.</summary>
public readonly record struct EditAccess(EditMode Mode, bool AllowCopy = true)
{
    /// <summary>Whether the view can display the value.</summary>
    public bool Visible => Mode is EditMode.Editable or EditMode.ReadOnly or EditMode.Disabled;
    /// <summary>Whether the view can move focus to this member.</summary>
    public bool Focusable => Mode is EditMode.Editable or EditMode.ReadOnly;
    /// <summary>Whether this member can contribute to a copied selection.</summary>
    public bool CanCopy => AllowCopy && Focusable;
    /// <summary>Whether this view permits input.</summary>
    public bool CanEdit => Mode == EditMode.Editable;
    /// <summary>Combine parent and child permissions, keeping the more restrictive policy.</summary>
    public EditAccess Restrict(EditAccess child) =>
        new(!Visible || !child.Visible ? EditMode.Hidden : (EditMode)Math.Min((int)Mode, (int)child.Mode),
            AllowCopy && child.AllowCopy);
}

/// <summary>Outcome of a rectangular paste.</summary>
public enum PasteResult
{
    /// <summary>Committed the entire rectangle to the draft.</summary>
    Applied,
    /// <summary>The source or target shape is unsuitable.</summary>
    Shape,
    /// <summary>At least one cell disallows editing.</summary>
    Denied,
    /// <summary>Conversion, construction or validation failed.</summary>
    Invalid,
    /// <summary>The selection no longer refers to the same draft.</summary>
    Stale,
}

// Short-lived binding to one specific row and generation, never a mutable display index.
/// <summary>A short-lived binding to a specific draft cell, including access and conversion policies.</summary>
public sealed class EditCell
{
    internal Draft Owner { get; }
    private readonly Func<EditAccess> access;
    private readonly Func<string> display;
    private readonly Func<string, bool>? write;
    private readonly Func<bool> changed;
    private readonly Func<bool> invalid;
    internal bool IsText { get; }
    internal string Address { get; }

    private EditCell(Draft owner, string address, Func<EditAccess> access, Func<string> display,
        Func<string, bool>? write, Func<bool> changed, Func<bool> invalid, bool text)
        => (Owner, Address, this.access, this.display, this.write, this.changed, this.invalid, IsText) =
            (owner, address, access, display, write, changed, invalid, text);

    /// <summary>Current access after applying binding restrictions.</summary>
    public EditAccess Access => access();
    /// <summary>Visible input or formatted value. Hidden cells return null.</summary>
    public string? Text => Access.Visible ? display() : null;
    /// <summary>Whether this visible cell contains a changed value.</summary>
    public bool IsChanged => Access.Visible && changed();
    /// <summary>Whether this visible cell contains unconverted input.</summary>
    public bool IsInvalid => Access.Visible && invalid();

    // Direct entry preserves malformed text. A paste instead rolls the entire rectangle back.
    /// <summary>Attempt direct input. A failed conversion retains the invalid text for correction.</summary>
    public bool Input(string text) => Access.CanEdit && Stage(text);
    internal bool Stage(string text) => write?.Invoke(text) == true;

    internal static EditCell Bind<T>(Draft owner, EditField<T> field, Func<EditAccess> policy,
        Func<T, string> format, Func<string, (bool Success, T Value)>? parse)
    {
        EditAccess Access()
        {
            _ = field.IsChanged; // Check generation and row before evaluating the application policy.
            var current = policy();
            return parse is null ? current.Restrict(new(EditMode.ReadOnly)) : current;
        }
        return new(owner, field.Address, Access, () => field.InvalidText ?? format(field.Value),
            parse is null ? null : s => field.SetInput(s, parse), () => field.IsChanged,
            () => field.InvalidText != null, typeof(T) == typeof(string));
    }
}

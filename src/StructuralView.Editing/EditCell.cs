namespace Immutive.StructuralView.Editing;

// Default-initialized access fails closed. Parent containers can only restrict their children.
public enum EditMode { Hidden, Disabled, ReadOnly, Editable }

public readonly record struct EditAccess(EditMode Mode, bool AllowCopy = true)
{
    public bool Visible => Mode is EditMode.Editable or EditMode.ReadOnly or EditMode.Disabled;
    public bool Focusable => Mode is EditMode.Editable or EditMode.ReadOnly;
    public bool CanCopy => AllowCopy && Focusable;
    public bool CanEdit => Mode == EditMode.Editable;
    public EditAccess Restrict(EditAccess child) =>
        new(!Visible || !child.Visible ? EditMode.Hidden : (EditMode)Math.Min((int)Mode, (int)child.Mode),
            AllowCopy && child.AllowCopy);
}

public enum PasteResult { Applied, Shape, Denied, Invalid, Stale }

// Short-lived binding to one specific row and generation, never a mutable display index.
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

    public EditAccess Access => access();
    public string? Text => Access.Visible ? display() : null;
    public bool IsChanged => Access.Visible && changed();
    public bool IsInvalid => Access.Visible && invalid();

    // Direct entry preserves malformed text. A paste instead rolls the entire rectangle back.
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

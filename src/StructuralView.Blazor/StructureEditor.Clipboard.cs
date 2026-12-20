using Immutive.StructuralView.Editing;
using Microsoft.JSInterop;

namespace Immutive.StructuralView.Blazor;

/// <summary>Render a typed editing session, or create a session from Schema and Value.</summary>
public partial class StructureEditor<T, TFields> where T : class where TFields : IEditFields
{
    private readonly Dictionary<(string?, string), TableSelection> ranges = new();
    private long revision;

    private TableSelection Selection(string? address, string panel)
    {
        if (!ranges.TryGetValue((address, panel), out var selection))
            ranges[(address, panel)] = selection = new();
        return selection;
    }

    private async Task Transfer(TableSelection selection, Item[][] rows, Item[] columns, bool copying)
    {
        var range = selection.Resolve(rows, columns, copying);
        if (range == null) { notice = Text.CheckRange; return; }
        long start = ++revision;
        try
        {
            if (copying)
            {
                if (range.Copy() is not { } text) return;
                await JS.InvokeVoidAsync("navigator.clipboard.writeText", text);
                if (revision == start) notice = Text.Copied;
                return;
            }
            var value = await JS.InvokeAsync<string>("navigator.clipboard.readText");
            if (start != revision)
            {
                notice = Text.ViewChanged;
                return;
            }
            PasteCells(range, value);
        }
        catch (JSException)
        {
            notice = Text.ClipboardUnavailable;
        }
    }

    private void PasteCells(EditRange range, string value)
    {
        var result = edit.Paste(range, value, e => e is ArgumentException || ExpectedError?.Invoke(e) == true);
        notice = result == PasteResult.Applied ? Text.Pasted :
            Text.PasteFailed;
    }
}

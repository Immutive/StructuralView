using Immutive.StructuralView.Editing;
using Microsoft.JSInterop;

namespace Immutive.StructuralView.Blazor;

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
        if (range == null) { notice = L("Check range and access.", "範囲と権限を確認してください。"); return; }
        long start = ++revision;
        try
        {
            if (copying)
            {
                if (range.Copy() is not { } text) return;
                await JS.InvokeVoidAsync("navigator.clipboard.writeText", text);
                if (revision == start) notice = L("Copied", "コピーしました");
                return;
            }
            var value = await JS.InvokeAsync<string>("navigator.clipboard.readText");
            if (start != revision)
            {
                notice = L("The view changed. Select again.", "画面が更新されました。再選択してください。");
                return;
            }
            var result = edit.Paste(range, value, e => e is ArgumentException || ExpectedError?.Invoke(e) == true);
            notice = result == PasteResult.Applied ? L("Pasted", "貼り付けました") :
                L("Nothing pasted. Check shape, values and access.", "範囲・値・権限を確認してください。貼り付けませんでした。");
        }
        catch (JSException)
        {
            notice = L("Clipboard unavailable", "クリップボードを使用できません");
        }
    }
}

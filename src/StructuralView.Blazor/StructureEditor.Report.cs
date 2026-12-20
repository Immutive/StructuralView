using Immutive.StructuralView.Editing;
using Microsoft.JSInterop;

namespace Immutive.StructuralView.Blazor;

public partial class StructureEditor<T, TFields> where T : class where TFields : IEditFields
{
    private bool CanReport(Projection<T, TFields> view, Item[] pending) =>
        !edit.IsSaving && !edit.HasInvalidInput && !view.Locked && view.CanCopyOperations &&
        (pending.Length != 0 || view.Operations.Count != 0) &&
        pending.All(item => !item.Invalid && item.Input?.Access.CanCopy == true);

    private async Task DownloadReport()
    {
        long start = revision;
        try
        {
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import",
                "./_content/Immutive.StructuralView.Blazor/report.js");
            // Recheck the whole review, including other pages, after the asynchronous import.
            // 読み込み中の権限変更に備え、ページ外を含む確認対象全体を再評価する。
            if (!review || revision != start) return;
            var view = Project();
            var pending = Leaves(view.Items).Where(i => i.Pending).ToArray();
            if (!CanReport(view, pending)) return;
            string[] headers = [Text.Field, Text.Before, Text.After];
            var rows = pending.Select(i => new[] { i.Path, i.Before, i.After }).ToArray();
            await module.InvokeVoidAsync("download", Language.Equals(System.Globalization.CultureInfo.InvariantCulture) ? "en" : Language.TwoLetterISOLanguageName,
                Text.DraftChanges, headers, rows, view.Operations);
        }
        catch (JSException)
        {
            notice = Text.ReportUnavailable;
        }
    }
}

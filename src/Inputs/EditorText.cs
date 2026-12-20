using System.Globalization;
using System.Runtime.CompilerServices;
using Immutive.StructuralView.Editing;

namespace Immutive.StructuralView.Inputs;

// Keep the same resource keys in Blazor, WinForms and WPF. Per-view overrides take precedence.
// Blazor・WinForms・WPF でキーを共有し、各ビューの明示指定を優先する。
internal readonly struct EditorText(CultureInfo language, StructureLabels? labels)
{
    internal CultureInfo Language => language;
    private string Get(string en, string ja, [CallerMemberName] string key = "") =>
        labels?.ResourceResolver?.Invoke("EditorLabels." + key, language)
        ?? (language.TwoLetterISOLanguageName == "ja" ? ja : en);

    internal string Added => labels?.Added ?? Get("Added", "追加");
    internal string After => labels?.After ?? Get("After", "変更後");
    internal string Back => Get("Back to editor", "編集に戻る");
    internal string Before => labels?.Before ?? Get("Before", "変更前");
    internal string BeforePrefix => Get("Before: ", "変更前 ");
    internal string Changed => Get("Changed", "変更");
    internal string ChangedSinceOpen => Get("Changed since opening", "詳細を開いてからの変更");
    internal string ChangesOnly => Get("Changes and errors only", "変更とエラーのみ");
    internal string CheckFailed => Get("Check failed. Retry before saving.", "検証できませんでした。保存前に再試行してください。");
    internal string CheckRange => Get("Check range and access.", "範囲と権限を確認してください。");
    internal string CheckRequired => Get("Check before saving.", "保存前に検証してください。");
    internal string Checking => Get("Checking…", "検証中…");
    internal string ClipboardUnavailable => Get("Clipboard unavailable", "クリップボードを使用できません");
    internal string Close => Get("Close", "閉じる");
    internal string ConfirmWarnings => Get("Accept warnings and save", "警告を確認して保存");
    internal string Conflict => Get("The source changed. Resolve the conflict before saving.", "元データが更新されました。保存前に競合を解決してください。");
    internal string Copied => Get("Copied", "コピーしました");
    internal string Copy => Get("Copy", "コピー");
    internal string CopyRange => Get("Copy or paste a range", "範囲のコピーと貼り付け");
    internal string CountMany => Get("{0} changed · {1} errors", "変更 {0} 件・エラー {1} 件");
    internal string CountOne => Get("{0} changed · {1} error", "変更 {0} 件・エラー {1} 件");
    internal string Discard => Get("Discard unsaved edits?", "未保存の変更を破棄しますか？");
    internal string Download => Get("Download draft report (HTML)", "変更レポートをダウンロード（確定前・HTML）");
    internal string DraftChanges => Get("Draft changes", "変更内容（確定前）");
    internal string Editor => Get("Editor", "編集");
    internal string EmptyString => labels?.EmptyString ?? Get("Empty string", "空文字列");
    internal string ExternalUpdate => Get("External update. Reset to reload.", "外部更新があります。取消後に再読み込みします。");
    internal string Field => labels?.Item ?? Get("Field", "項目");
    internal string FirstRow => Get("First row", "開始行");
    internal string From => Get("From", "開始列");
    internal string General => Get("General", "基本");
    internal string IncludeFiltered => Get("Include filtered-out rows", "絞り込み対象外も表示");
    internal string InvalidInput => Get("Invalid input", "入力エラー");
    internal string LastRow => Get("Last row", "終了行");
    internal string Locked => Get("Some edits are locked. Restore access or reset before saving.", "編集制限を解除するか変更を取り消してください。");
    internal string Moved => labels?.Reordered ?? Get("Moved", "移動");
    internal string Next => Get("Next", "次へ");
    internal string Original => Get("Original", "変更前");
    internal string OriginalPrefix => Get("Original ", "元の値 ");
    internal string Page => Get("Page", "ページ");
    internal string Paste => Get("Paste", "貼り付け");
    internal string PasteFailed => Get("Nothing pasted. Check shape, values and access.", "範囲・値・権限を確認してください。貼り付けませんでした。");
    internal string Pasted => Get("Pasted", "貼り付けました");
    internal string Previous => Get("Previous", "前へ");
    internal string RangeDenied => Get("Check the range and permissions", "範囲と権限を確認してください");
    internal string RangeHelp => Get("Drag cells or use Shift + arrows · Ctrl+C / Ctrl+V", "ドラッグまたは Shift＋矢印で範囲選択 · Ctrl+C / Ctrl+V");
    internal string Rejected => Get("Save rejected", "保存されませんでした");
    internal string Removed => labels?.Removed ?? Get("Removed", "削除");
    internal string ReportUnavailable => Get("Report unavailable", "レポートを出力できません");
    internal string Reset => Get("Reset all", "すべて元に戻す");
    internal string Restore => Get("↺ Restore", "↺ 保存値に戻す");
    internal string RestoreField => Get("Restore saved value for {0}", "{0} を保存値に戻す");
    internal string Restricted => Get("A restricted or unavailable field needs attention.", "現在表示できない項目に確認が必要です。");
    internal string Review => Get("Review", "変更確認");
    internal string Row => Get("Row", "行");
    internal string Save => Get("Save", "保存");
    internal string SaveFailed => Get("Not saved. Check the values and retry.", "保存できませんでした。入力内容を確認してください。");
    internal string Saved => Get("Saved", "保存しました");
    internal string SelectAll => Get("Select all", "すべて選択");
    internal string SetNull => Get("Set null", "未設定にする");
    internal string To => Get("To", "終了列");
    internal string UnknownBits => Get("Unknown bits retained", "未知のビットを保持");
    internal string Unset => Get("Unset", "未設定");
    internal string ViewChanged => Get("The view changed. Select again.", "画面が更新されました。再選択してください。");
}

// Index once per render. Only resolve messages after the caller has checked visibility.
// 描画ごとに一度だけ索引を作り、表示権限の確認後にメッセージを解決する。
internal sealed class EditorIssues
{
    private readonly ILookup<string, EditProblem> byAddress;
    private readonly HashSet<string>? unavailable;

    internal EditorIssues(IReadOnlyList<EditProblem> problems)
    {
        byAddress = problems.ToLookup(p => p.Target, StringComparer.Ordinal);
        if (problems.Count != 0)
            unavailable = byAddress.Select(g => g.Key).Where(k => k.Length > 0).ToHashSet(StringComparer.Ordinal);
    }

    internal bool Restricted => unavailable is { Count: > 0 };
    internal bool CanShow(EditProblem problem) => unavailable?.Contains(problem.Target) != true;
    internal IEnumerable<EditProblem> Global => byAddress[string.Empty];

    internal IEnumerable<EditProblem> AtVisibleField(string address)
    {
        unavailable?.Remove(address);
        return byAddress[address];
    }

    internal static string? Describe(IEnumerable<EditProblem> issues, CultureInfo language,
        bool warnings = false, Func<EditProblem, string>? translate = null)
    {
        string? result = null;
        foreach (var problem in issues)
        {
            if (problem.Warning != warnings) continue;
            string message = translate?.Invoke(problem) ?? problem.GetMessage(language);
            result = result == null ? message : result + " · " + message;
        }
        return result;
    }
}

using System.Globalization;
using EditingDomain;
using Immutive.StructuralView;
using Immutive.StructuralView.Editing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace DemoSite;

public partial class ComparisonDemo
{
    [Parameter] public bool Japanese { get; set; }
    [Inject] private IJSRuntime Js { get; set; } = default!;
    private string T(string en, string ja) => Japanese ? ja : en;
    private const string Key = "StructuralView.Shipment.Favorite";
    private const int Price = 1, Quantity = 2, Fee = 4;
    private int view = Price | Quantity;
    private string basis = "saved", notice = "";
    private bool deny, removed;
    private int Active => view & ~(deny ? Price : 0) & ~(removed ? Fee : 0);
    private void ClearNotice() => notice = "";
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;
    private static Shipment Model(decimal price, int count, decimal fee) =>
        new(new(10, 20), [new(7, price, count)], fee, null);
    private static readonly Shipment Start = Model(5, 2, 1);
    private readonly ShipmentEditSession session = Shipment.StructureSchema.BeginEdit(Start);
    private Shipment? imported;
    private (int Mask, string Label)[] Views =>
        [(Quantity, T("Starter", "入門")), (Price | Quantity, T("Details", "詳細")),
         (Price, T("Pricing", "価格管理")), (Price | Quantity | Fee, T("Administrator", "管理者"))];
    private IEnumerable<(string Id, string Label, Shipment Value)> Sources
    {
        get
        {
            yield return ("saved", T("Last saved", "前回保存"), session.Original);
            yield return ("start", T("At opening", "編集開始時"), Start);
            yield return ("defaults", T("Defaults", "初期設定"), Model(0, 1, 0));
            yield return ("standard", T("Standard", "標準テンプレート"), Model(8, 2, 1));
            if (imported != null) yield return ("file", T("Local file", "別ファイル"), imported);
        }
    }

    private static StructureSelection<Shipment> Select(int bit)
    {
        var fields = Shipment.StructureFields;
        var parcel = fields.Parcels.ByKey(7);
        return bit switch { Price => parcel.Price, Quantity => parcel.Quantity, Fee => fields.Fee,
            _ => throw new ArgumentOutOfRangeException(nameof(bit)) };
    }
    private static string Selection(int mask) => Shipment.StructureSchema.Select(
        new[] { Price, Quantity, Fee }.Where(bit => (mask & bit) != 0).Select(Select).ToArray()).SaveSelection();

    private async Task Store()
    {
        if (Active != view) return;
        try
        {
            await Js.InvokeVoidAsync("sessionStorage.setItem", Key, Selection(view));
            notice = T("Selection saved in this tab.", "このタブに項目を保存しました。");
        }
        catch (JSException) { notice = T("Storage unavailable.", "保存領域を利用できません。"); }
    }

    private async Task Restore()
    {
        try
        {
            var saved = await Js.InvokeAsync<string?>("sessionStorage.getItem", Key);
            if (saved == null) { notice = T("No favorite.", "お気に入りがありません。"); return; }
            var schema = Shipment.StructureSchema;
            if (removed) schema = schema.Without(Shipment.StructureFields.Fee);
            // Only accept this editor's known layouts. A saved selection never grants access.
            // この画面で定義した配置だけを認め、復元時にも現在の権限を適用する。
            string selection = schema.RestoreSelection(saved).SaveSelection();
            var match = Views.FirstOrDefault(item => Selection(item.Mask) == selection);
            if (match.Mask == 0 || (deny && (match.Mask & Price) != 0))
            {
                notice = T("Selection unavailable.", "この選択は利用できません。");
                return;
            }
            view = match.Mask;
            notice = T("Favorite restored.", "お気に入りを復元しました。");
        }
        catch (StructureSelectionRestoreException) { notice = T("Selection no longer valid.", "選択した項目を復元できません。"); }
        catch (JSException) { notice = T("Storage unavailable.", "保存領域を利用できません。"); }
    }

    private bool HiddenChanges
    {
        get
        {
            var parcel = session.Fields.Parcels.ByKey(7);
            return ((Active & Price) == 0 && parcel.Price.IsChanged) ||
                ((Active & Quantity) == 0 && parcel.Quantity.IsChanged) || ((Active & Fee) == 0 && session.Fields.Fee.IsChanged);
        }
    }

    private IEnumerable<(int Bit, string Label, EditCell Cell)> Fields()
    {
        var parcel = session.Fields.Parcels.ByKey(7);
        EditAccess Access(int bit) => (Active & bit) != 0 ? new(EditMode.Editable) : default;
        EditCell Money(EditField<decimal> field, int bit) => field.Bind(() => Access(bit), v => v.ToString(Numbers),
            s => (decimal.TryParse(s, NumberStyles.AllowDecimalPoint, Numbers, out var n), n));
        if ((Active & Price) != 0) yield return (Price, T("Price", "単価"), Money(parcel.Price, Price));
        if ((Active & Quantity) != 0) yield return (Quantity, T("Quantity", "数量"), parcel.Quantity.Bind(
            () => Access(Quantity), v => v.ToString(Numbers), s => (int.TryParse(s, out var n) && n is >= 1 and <= 999, n)));
        if ((Active & Fee) != 0) yield return (Fee, T("Fee", "送料"), Money(session.Fields.Fee, Fee));
    }

    private string[] Headers => [T("Field", "項目"), T("Reference", "比較値"), T("Draft", "下書き")];
    private sealed record Report(string Title, string[][] Rows);
    private Report? Compare()
    {
        if (Active == 0 || !session.TryBuild(out var candidate, out _)) return null;
        var source = Sources.Single(s => s.Id == basis);
        var fields = Fields().ToArray();
        var rows = new List<string[]>();
        foreach (var field in fields)
        {
            var selected = Shipment.StructureSchema.Select(Select(field.Bit));
            foreach (var change in selected.Compare(source.Value, candidate).Changes)
                rows.Add([field.Label, Convert.ToString(change.Before?.Value, Numbers)!, Convert.ToString(change.After?.Value, Numbers)!]);
        }
        return new($"{source.Label} · {T("Parcel", "荷物")} 7 · {string.Join(", ", fields.Select(f => f.Label))}", rows.ToArray());
    }

    private bool CanSave => session.HasChanges && !session.HasInvalidInput && !HiddenChanges;
    private Task Save() => session.CommitAsync((value, _) => Task.FromResult<Shipment?>(CanSave ? value : null));

    private async Task Download()
    {
        try
        {
            await using var js = await Js.InvokeAsync<IJSObjectReference>("import", "./_content/Immutive.StructuralView.Blazor/report.js");
            if (Compare() is { } report)
                await js.InvokeVoidAsync("download", Japanese ? "ja" : "en", report.Title, Headers, report.Rows, Array.Empty<string>());
        }
        catch (JSException) { notice = T("Download failed.", "出力できませんでした。"); }
    }

    private async Task ReadFile(InputFileChangeEventArgs args)
    {
        imported = null;
        basis = "saved";
        notice = T("Expected a single row for parcel 7.", "荷物 7 の 1 行を指定してください。");
        if (args.File.Size > 1024) return;
        try
        {
            using var reader = new StreamReader(args.File.OpenReadStream(1024));
            if ((await reader.ReadToEndAsync()).Trim().Split(',') is [ "7", var p, var q, var f ] &&
                decimal.TryParse(p, NumberStyles.AllowDecimalPoint, Numbers, out var price) &&
                int.TryParse(q, out var count) && count is >= 1 and <= 999 &&
                decimal.TryParse(f, NumberStyles.AllowDecimalPoint, Numbers, out var fee))
            {
                imported = Model(price, count, fee);
                basis = "file";
                notice = "";
            }
        }
        catch (IOException) { notice = T("File unavailable.", "ファイルを読み取れません。"); }
    }
}

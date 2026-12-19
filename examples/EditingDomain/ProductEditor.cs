using System.Globalization;
using Immutive.StructuralView.Editing;

namespace EditingDomain;

// One source of rules for the table, detail view, clipboard and save.
// 表・詳細・クリップボード・保存の各処理で同じ規則を使う。
public sealed class ProductEditor
{
    public EditSession<Dispatch, DispatchStructureEditing.Fields0> Session { get; } =
        Dispatch.StructureSchema.BeginEdit(new Dispatch([
            new(1, [new(7, "Pen", 5m, 1), new(8, "Paper", 4m, 2)]),
            new(2, [new(7, "Bag", 3m, 1)])]));
    public EditAccess Access { get; private set; } = new(EditMode.Editable);
    public bool LimitFee { get; private set; } = true;
    public ProductEditor() => Session.ValidateWith(Validate);

    public void SetAccess(EditAccess access, bool limitFee)
    {
        Access = access;
        LimitFee = limitFee;
        Session.Refresh();
    }

    public sealed record Row(int Depot, int Id, string Name, EditCell Price, EditCell Fee,
        Func<decimal> Amount);

    public Row Bind(int depot, int key)
    {
        var item = Session.Fields.Depots.ByKey(depot).Products.ByKey(key);
        var price = item.Price.Bind(() => Access, n => n.ToString(CultureInfo.InvariantCulture),
            text => (decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                out var n) && n is >= 0 and <= 1000, n));
        var fee = item.Fee.Bind(() => Access.Restrict(new(LimitFee && item.Price.Value >= 8
                ? EditMode.ReadOnly : EditMode.Editable)),
            n => n.ToString(CultureInfo.InvariantCulture),
            text => (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) &&
                     n is >= 0 and <= 100, n));
        return new(depot, key, item.Name.Value, price, fee,
            () => Access.Visible ? item.Price.Value + item.Fee.Value : 0m);
    }

    // Keep both keys. Product IDs repeat in different depots.
    // 倉庫ごとに商品 ID が重複するので両方のキーを保持する。
    public IEnumerable<Row> Filter(string name = "", decimal minimum = 0)
    {
        if (!Access.Visible) yield break;
        var depots = Session.Fields.Depots;
        foreach (var d in depots.Keys())
        {
            var products = depots.ByKey(d).Products;
            foreach (var k in products.Keys())
            {
                var p = products.ByKey(k);
                if (p.Price.Value >= minimum && p.Name.Value.Contains(name, StringComparison.OrdinalIgnoreCase))
                    yield return Bind(d, k);
            }
        }
    }

    private IEnumerable<EditProblem> Validate(DispatchStructureEditing.Fields0 fields)
    {
        if (!Access.CanEdit)
        {
            if (fields.HasChanges) yield return new("", "locked");
            yield break;
        }
        foreach (var d in fields.Depots.Keys())
        {
            var products = fields.Depots.ByKey(d).Products;
            if (products.Count is < 1 or > 10) yield return new("", "count");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in products.Keys())
            {
                var p = products.ByKey(k);
                var target = $"price-{d}-{k}";
                if (!names.Add(p.Name.Value)) yield return new(target, "duplicate");
                if (p.Price.InvalidText != null || p.Price.Value is < 0 or > 1000)
                    yield return new(target, "price");
                if (p.Fee.InvalidText != null || p.Fee.Value is < 0 or > 100)
                    yield return new($"fee-{d}-{k}", "fee");
                if (LimitFee && p.Fee.IsChanged && p.Price.Value >= 8)
                    yield return new(target, "locked");
                if (p.Price.Value > 500) yield return new(target, "high", true);
            }
        }
    }
}

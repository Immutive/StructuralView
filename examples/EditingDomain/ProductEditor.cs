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
    private int nextKey = 100;
    public bool Express => Session.Fields.Express.Value;
    public IReadOnlyList<string> Carriers => Express ? ["Air", "Courier"] : ["Ground", "Courier"];
    public int MaxFee => Express ? 10 : 100;

    public void SetExpress(bool value)
    {
        if (Access.CanEdit) Session.Fields.Express.Set(value);
    }

    public void SelectCarrier(string? value)
    {
        if (Access.CanEdit && (value is null || Carriers.Contains(value))) Session.Fields.Carrier.Set(value);
    }

    // Copy the current typed values, never the draft identity or validation errors.
    // 現在の型付きの値だけを複製し、行の識別子や入力エラーは引き継がない。
    public int? Duplicate(int depot, int key)
    {
        if (!Access.CanEdit) return null;
        var products = Session.Fields.Depots.ByKey(depot).Products;
        var row = products.ByKey(key);
        if (products.Count >= 10 || row.Price.InvalidText != null || row.Fee.InvalidText != null) return null;
        int id = checked(nextKey++);
        products.Add(new(id, $"{row.Name.Value} ({id})", row.Price.Value, row.Fee.Value));
        return id;
    }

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
                     n >= 0 && n <= MaxFee, n));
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
        if (Express && fields.Carrier.Value is null || fields.Carrier.Value is { } carrier && !Carriers.Contains(carrier))
            yield return new("grid-carrier", "carrier");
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
                if (p.Fee.InvalidText != null || p.Fee.Value < 0 || p.Fee.Value > MaxFee)
                    yield return new($"fee-{d}-{k}", "fee");
                if (LimitFee && p.Fee.IsChanged && p.Price.Value >= 8)
                    yield return new(target, "locked");
                if (p.Price.Value > 500) yield return new(target, "high", true);
            }
        }
    }
}

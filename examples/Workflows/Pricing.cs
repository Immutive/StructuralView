using System.Globalization;
using Immutive.StructuralView;

namespace Workflows;

[GenerateStructureSchema("service")]
internal sealed record Service(int Id, int Quantity, decimal Price);

[GenerateStructureSchema("amounts")]
internal sealed record Amounts(decimal Net, decimal Tax);

[GenerateStructureSchema("quote")]
internal sealed record Quote(Amounts Charges);

internal static class Pricing
{
    private sealed record Plan(Service Base, Service[] Extras);

    public static string Run(int input)
    {
        // One definition covers the base service and each add-on. Keep their identities distinct.
        // 基本サービスと追加オプションは同じ定義を使い、配置の ID は分ける。
        var price = Service.StructureFields.Price;
        var service = Service.StructureSchema.WithContract(price, new(unitId: "EUR"))
            .WithFormat(price, (amount, culture) => amount.ToString("F2", culture) + " EUR");
        var definition = StructureSchema.Define("subscriptions", (StructureBuilder<Plan> b) =>
            (b.Group(nameof(Plan.Base), p => p.Base, service),
             b.Repeat(nameof(Plan.Extras), p => p.Extras, x => x.Id, service)), out var fields);
        var (core, extras) = fields;
        var plans = definition.WithFieldId(core, "base-service").WithFieldId(extras, "extra-services");
        var data = new Plan(new(1, 1, 40), [new(2, input, 5)]);
        var label = service.Read(data.Base).ForDisplay(new() { Culture = CultureInfo.InvariantCulture })
            .Values.Single(v => v.Name == "Price").Text;
        if (label != "40.00 EUR") throw new InvalidOperationException("The tariff lost its currency.");

        static Amounts Calculate(Service s) => new(s.Quantity * s.Price, s.Quantity * s.Price / 5);
        var priced = plans.ExtendShared(service, Amounts.StructureSchema, Calculate, out var amounts);
        var net = amounts.Get(Amounts.StructureFields.Net);
        var selected = priced.Select(core.Get(net), extras.ByKey(2).Get(net));

        // A visitor sums only the two chosen amounts. No display strings need parsing.
        // 選んだ 2 つの金額だけを集計する。表示文字列を数値に戻す処理は不要。
        var sum = new Total();
        if (!selected.IsSelected || selected.IsRecursive || !selected.VisitValues(data, ref sum) ||
            sum.Amount != 40 + 5 * input)
            throw new InvalidOperationException("The net total should include the base service and option 2.");

        // Use the quote ID once per schema. Groups receive the plan. Repeats receive individual services.
        // 見積もりの ID は一つの定義に一度だけ追加できる。グループでは契約、繰り返しでは各サービスを受け取る。
        static Quote QuoteFor(Service service) => new(Calculate(service));
        var single = plans.Extend(core, Quote.StructureSchema, plan => QuoteFor(plan.Base), out var fixedPrice);
        var options = plans.Extend(extras, Quote.StructureSchema, QuoteFor, out var extraPrice);
        StructureSelection<Quote> tax = Quote.StructureFields.Charges.Tax;
        var fixedTax = single.Select(core.Get(fixedPrice.Get(tax))).Read(data).Values.Single().Value;
        var extraTax = options.Select(extras.ByKey(2).Get(extraPrice.Get(tax))).Read(data).Values.Single().Value;
        if (!Equals(fixedTax, 8m) || !Equals(extraTax, (decimal)input))
            throw new InvalidOperationException("Tax must be calculated per branch.");

        // Compare the extra charges with the plan summary without selecting individual columns.
        // 全項目を読むときは個別の項目を受け取らず、オプションの明細金額を合計と突き合わせる。
        var statement = plans.Extend(b => b.Scalar("ExtraTotal", p => p.Extras.Sum(s => s.Quantity * s.Price)))
            .Extend(extras, "charges", b => b.Scalar("ExtraCost", s => s.Quantity * s.Price));
        var charges = statement.Read(data).Values.ToArray();
        if (charges.Single(v => v.Path.LastSegment?.MemberId == "ExtraTotal").Value is not decimal billed ||
            billed != charges.Where(v => v.Path.LastSegment?.MemberId == "ExtraCost").Sum(v => (decimal)v.Value!))
            throw new InvalidOperationException("The extra charges must add up.");

        CheckPlacement(plans, service, core, data);
        CompareRates(input);
        return $"{plans.Id} · {label} + {input} × 5 EUR = {sum.Amount} EUR + {fixedTax} / {extraTax} EUR tax";
    }

    private static void CheckPlacement(StructureSchema<Plan> plans, StructureSchema<Service> service,
        StructureGroup<Plan, Service> core, Plan input)
    {
        // Apply a renewal discount to the base only, then add a billable flag and a shared rate.
        // 継続割引は基本サービスだけに加え、課金対象の判定と共通の料金を別々に追加する。
        var renewal = plans.Transform(core, d => d.ExtendRoot(b => b.Scalar("Discount", s => s.Price * 0.1m)))
            .Extend("reference", b => b.Scalar("PlanCode", p => $"P{p.Base.Id}"))
            .ExtendAll<Service>("billing", b => b.Scalar("Billable", s => s.Quantity > 0));
        var values = renewal.Read(input).Values.ToArray();
        if (!Equals(values.Single(v => v.Path.LastSegment?.MemberId == "Discount").Value, 4m)
            || values.Count(v => v.Path.LastSegment?.MemberId == "Billable" && v.Value is true) != 2
            || !values.Any(v => v.Value is "P1"))
            throw new InvalidOperationException("Check the scope of the discount.");

        var gross = plans.ExtendShared(service, "gross", b =>
            b.Scalar("Gross", s => s.Price * s.Quantity * 1.2m, contract: new(unitId: "EUR")));
        decimal total = gross.Read(input).Values.Where(v => v.Path.LastSegment?.MemberId == "Gross")
            .Sum(v => (decimal)v.Value!);
        if (total != 48m + 6m * input.Extras[0].Quantity)
            throw new InvalidOperationException("Tax-inclusive pricing should cover both placements.");
    }

    private struct Total : IStructureValueVisitor
    {
        public decimal Amount;
        public bool Value<TValue>(in StructureVisitPath path, TValue value)
        {
            if (path.LastSegment?.MemberId != "Net" || value is not decimal net) return false;
            Amount += net;
            return true;
        }
    }

    private sealed record Rate(decimal? Number, string? Status = null);
    private sealed record Offer(Rate Rate);

    private static void CompareRates(int price)
    {
        // Equality in cents applies only to prices. A pending quote is a separate state.
        // 金額だけをセント単位で比較する。見積もり待ちは別の状態として扱う。
        var offers = StructureSchema.Define("offers", (StructureBuilder<Offer> b) =>
            b.Scalar("Rate", x => x.Rate), out var rate);
        static decimal Cents(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        var cents = EqualityComparer<decimal>.Create((x, y) => Cents(x) == Cents(y), v => Cents(v).GetHashCode());
        var schema = offers.WithVariant(rate, r => (r.Number.HasValue, r.Number.GetValueOrDefault()))
            .WithVariantComparer(rate, cents, EqualityComparer<Rate>.Default, "cents/v1");
        var original = new Offer(new(price));
        if (schema.Compare(original, new Offer(new(price + 0.002m))).HasChanges ||
            !schema.Compare(original, new Offer(new(null, "pending"))).HasChanges)
            throw new InvalidOperationException("The status change must be visible even when prices round to the same cent.");
    }
}

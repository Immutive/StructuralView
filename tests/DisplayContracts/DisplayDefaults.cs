using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Resources;
using Immutive.StructuralView;

namespace OrderExample;

[GenerateStructureSchema("estimate")]
[StructureDisplayResource(typeof(EstimateLabels), KeyPattern = "{Type}_{Id}")]
internal sealed class Estimate(decimal amount, decimal shipping, decimal tax)
{
    internal static int Reads;

    [StructureSchemaMemberId("Net")]
    [DisplayFormat(DataFormatString = "{0:N2}")]
    public decimal Amount { get { Reads++; return amount; } }

    [StructureDisplayResourceKey(nameof(EstimateLabels.Freight)), StructureDisplay(Hidden = true)]
    public decimal Shipping { get { Reads++; return shipping; } }

    [StructureDisplayOrder(-1), DisplayFormat(DataFormatString = "{0:N2}")]
    public decimal Tax { get { Reads++; return tax; } }
}

[GenerateStructureSchema("offer")]
[StructureDisplayResource(typeof(EstimateLabels))]
internal sealed record Offer(
    [property: StructureDisplay(Flatten = true, FlattenSeparator = "/", FlattenSeparatorKey = nameof(EstimateLabels.Join))]
    Estimate Total,
    [property: StructureDisplay(CollectionDisplay = StructureCollectionDisplay.List)]
    ImmutableArray<Charge> Lines,
    [property: StructureDisplay(CollectionDisplay = StructureCollectionDisplay.Entries)]
    ImmutableDictionary<ChargeKind, decimal> Rates);

[StructureDisplayResource(typeof(EstimateLabels), KeyPattern = "{Namespace}_{Type}_{Member}")]
internal sealed record Charge([property: StructureSchemaKey] int Id, ChargeKind Kind);

[StructureDisplayResource(typeof(EstimateLabels))]
internal enum ChargeKind { Standard, Special }

internal sealed record HiddenRate([property: StructureSchemaKey, StructureSchemaIgnore] ChargeKind Kind, int Amount);
internal sealed record VisibleRate([property: StructureSchemaKey] ChargeKind Kind, int Amount);

[GenerateStructureSchema("rates")]
internal sealed record RateCard(HiddenRate[] Rates);

[GenerateStructureSchema("listed")]
internal sealed record ListedRates(VisibleRate[] Rates);

[GenerateStructureSchema("kinds")]
internal sealed record RateKinds(ChargeKind[][] Kinds);

[GenerateStructureSchema("without-kinds")]
internal sealed record WithoutKinds([property: StructureSchemaIgnore] ChargeKind Kind);

internal static class EstimateLabels
{
    internal static int Reads;
    private static readonly ResourceManager Resources = new(typeof(EstimateLabels));
    public static string Freight { get { Reads++; return Resources.GetString(nameof(Freight))!; } }
    public const string Join = nameof(Join);
}

[GenerateStructureSchema("parts")]
internal sealed record Part(
    [property: Display(Name = nameof(EstimateLabels.Freight), ResourceType = typeof(EstimateLabels))] int Cost,
    [property: StructureDisplayResourceKey(nameof(EstimateLabels.Freight), ResourceType = typeof(EstimateLabels))]
    ImmutableArray<Part> Parts);

[GenerateStructureSchema("series")]
internal sealed record AtomicSeries(
    [property: StructureSchemaScalar] IEnumerable<int> Items,
    [property: StructureSchemaScalar] ChargeKind[] Kinds);

internal static class DisplayDefaults
{
    private static readonly CultureInfo Ja = CultureInfo.GetCultureInfo("ja");
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr");
    private static readonly StructureStyle Japanese = new()
    {
        UICulture = CultureInfo.GetCultureInfo("ja-JP"), Culture = CultureInfo.InvariantCulture
    };

    public static void Verify()
    {
        foreach (var schema in new[] { Estimate.StructureSchema, StructureSchema.From<Estimate>("estimate") })
        {
            Estimate.Reads = 0;
            // 表示では親言語や既定言語を使う。検査ではそのファイルにある翻訳だけを数える。
            // Display can fall back to parent or default resources. The check counts only translations in the requested file.
            Check(schema.GetFields().Select(f => f.GetDisplayName(Fr)).SequenceEqual(["Montant", "Shipping", "Tax"]));
            Check(schema.GetFields().Select(f => f.GetDisplayName(Japanese.UICulture)).SequenceEqual(["商品代", "送料", "税額"]));
            Check(schema.GetMissingTranslations(CultureInfo.InvariantCulture).Count == 0);
            Check(schema.GetMissingTranslations(Ja).Count == 0);
            Check(schema.GetMissingTranslations(Fr).Select(x => x.Key).SequenceEqual(["Freight", "Estimate_Tax"]));
            Check(schema.GetMissingTranslations(Japanese.UICulture).Select(x => x.Key)
                .SequenceEqual(["Estimate_Net", "Freight", "Estimate_Tax"]));
            Check(Estimate.Reads == 0 && EstimateLabels.Reads == 0);

            var comparison = schema.Compare(new Estimate(1000m, 100m, 110m), new Estimate(1200m, 200m, 140m));
            var paths = comparison.Changes.Select(c => c.Path).ToArray();
            Check(paths.Select(p => p.ToString()).SequenceEqual(["$.Net", "$.Shipping", "$.Tax"]));
            var regular = comparison.ForDisplay(Japanese);
            Check(regular.After.Values.Select(n => (n.Name, n.Text))
                .SequenceEqual([("税額", "140.00"), ("商品代", "1,200.00")]));
            Check(regular.HiddenChangeCount == 1);

            var full = Japanese.WithMember(Estimate.StructureFields.Shipping, new() { Hidden = false });
            Check(comparison.ForDisplay(full).After.Values.Select(n => n.Name).SequenceEqual(["税額", "商品代", "送料"]));
            Check(comparison.ForDisplay(Japanese with { UseDefaultPlacement = false }).After.Values
                .Select(n => (n.Name, n.Text)).SequenceEqual([("商品代", "1,200.00"), ("送料", "200"), ("税額", "140.00")]));
            Check(comparison.ForDisplay(Japanese with { UseDefaults = false }).After.Values
                .Select(n => (n.Name, n.Text)).SequenceEqual([("Net", "1200"), ("Shipping", "200"), ("Tax", "140")]));

            var taxPath = StructurePath.Root.AppendMember(nameof(Estimate.Tax));
            var compact = Japanese.WithType<decimal>(new() { Hidden = true })
                .WithMember(Estimate.StructureFields.Amount,
                    new() { Hidden = false, UseDefaultLabel = false, UseDefaultFormat = false })
                .WithPath(taxPath, new() { Hidden = false, ClearOrder = true });
            var view = comparison.ForDisplay(compact);
            Check(view.After.Values.Select(n => (n.Name, n.Text)).SequenceEqual([("Net", "1200"), ("税額", "140.00")]));
            Check(view.HiddenChangeCount == 1 && comparison.Changes.Select(c => c.Path).SequenceEqual(paths));
            Check(Estimate.Reads == 6);
        }

        foreach (var schema in new[] { Offer.StructureSchema, StructureSchema.From<Offer>("offer") })
            VerifyNested(schema);
        VerifyResources();
        VerifyEffectiveShapes();
        VerifyEnumLabels();
        UseCase.Verified(28);
        var names = new StructureLabels
        {
            ResourceResolver = (key, culture) => culture.Name != "fr" ? null : key switch
            {
                "RenderLabels.Root" => "Racine",
                "RenderLabels.Item" => "Élément",
                "RenderLabels.Key" => "Clé",
                _ => throw new InvalidOperationException("Only the requested label should be resolved.")
            }
        };
        var map = StructureSchema.From<Dictionary<int, string>>("map");
        var root = map.GetFields().Single();
        var key = map.GetFields(root).Single(f => f.IsMapKey);
        var value = map.GetFields(root).Single(f => !f.IsMapKey);
        Check(root.GetDisplayName(Fr, names) == "Racine");
        Check(key.GetDisplayName(Fr, names) == "Clé" && value.GetDisplayName(Fr, names) == "Élément");
        Check(key.GetDisplayName(Fr, names with { Key = "Code" }) == "Code");
        Check(key.GetDisplayName(Ja, names) == "キー");
        Check(Estimate.StructureFields.Amount.Info.GetDisplayName(Fr, names) == "Montant");
        UseCase.Verified(33);
    }

    private static void VerifyEnumLabels()
    {
        var missing = new StructureResourceKey(typeof(EstimateLabels), "ChargeKind_Special");
        var standard = new StructureResourceKey(typeof(EstimateLabels), "ChargeKind_Standard");
        var rate = StructureSchema.Define<HiddenRate>("rate", b => b.Scalar(nameof(HiddenRate.Amount), r => r.Amount));
        var manual = StructureSchema.Define<RateCard>("rates", b => b.WithDisplayDefaults(new(), standard, missing)
            .Repeat(nameof(RateCard.Rates), card => card.Rates, r => r.Kind, rate,
                keyLabel: (kind, culture) => (kind == ChargeKind.Standard ? standard : missing).GetString(culture)));
        var sample = new RateCard([new(ChargeKind.Special, 100)]);
        var revised = new RateCard([new(ChargeKind.Special, 200)]);
        foreach (var schema in new[] { RateCard.StructureSchema, StructureSchema.From<RateCard>("rates"), manual })
        {
            Check(schema.GetMissingTranslations(Fr).Single() == missing && schema.GetMissingTranslations(Ja).Count == 0);
            var comparison = schema.Compare(sample, revised);
            var change = comparison.Changes.Single();
            Check(change is { Kind: StructureChangeKind.Modified, Before.Value: 100, After.Value: 200 });
            Check(change.Path[1].Key is ChargeKind.Special);
            foreach (var (culture, label) in new[] { (Ja, "特別"), (Fr, "Special") })
            {
                var displayed = comparison.ForDisplay(Japanese with { UICulture = culture });
                var item = displayed.After.Root!.Children.Single().Children.Single();
                Check(item.Name == label && item.GetSourcePath()[1].Key is ChargeKind.Special);
                Check(item.Children.Single().GetSourcePath().Equals(change.Path));
            }
            Check(comparison.Changes.Single().Path.Equals(change.Path));
        }

        foreach (var schema in new[] { ListedRates.StructureSchema, StructureSchema.From<ListedRates>("listed") })
            Check(schema.GetMissingTranslations(Fr).Single() == missing);
        foreach (var schema in new[] { WithoutKinds.StructureSchema, StructureSchema.From<WithoutKinds>("without-kinds") })
            Check(schema.GetMissingTranslations(Fr).Count == 0);

        foreach (var schema in new[] { RateKinds.StructureSchema, StructureSchema.From<RateKinds>("kinds") })
        {
            Check(schema.GetMissingTranslations(Fr).Single() == missing);
            Check(schema.Read(new([[ChargeKind.Special]])).ForDisplay(Japanese).Values.Single().Text == "特別");
        }
        Check(StructureSchema.From<ChargeKind[][]>("root").GetMissingTranslations(Fr).Single() == missing);
        Check(StructureSchema.From<HiddenRate[]>("root").GetMissingTranslations(Fr).Single() == missing);
        var byPosition = StructureSchema.From<RateCard>("no-key", rules =>
            rules.For<RateCard>().Member(c => c.Rates).Elements<HiddenRate>().Positional());
        Check(byPosition.GetMissingTranslations(Fr).Count == 0);
        var atomic = StructureSchema.From<RateKinds>("atomic", rules =>
            rules.For<RateKinds>().Member(c => c.Kinds).Elements<ChargeKind[]>().AsScalar());
        Check(atomic.GetMissingTranslations(Fr).Count == 0);
    }

    private static void VerifyNested(StructureSchema<Offer> schema)
    {
        Estimate.Reads = 0;
        var missing = schema.GetMissingTranslations(Fr);
        Check(missing.Select(k => k.Key).Order().SequenceEqual(
            ["ChargeKind_Special", "Estimate_Tax", "Freight", "Join", "OrderExample_Charge_Kind"]));
        Check(missing.All(k => k.ResourceType == typeof(EstimateLabels)));
        Check(schema.GetMissingTranslations(Ja).Count == 0);
        Check(schema.GetMissingTranslations(CultureInfo.InvariantCulture).Single().Key == nameof(EstimateLabels.Join));
        Check(Estimate.Reads == 0 && EstimateLabels.Reads == 0);

        var model = new Offer(new(1200m, 200m, 140m), [new(7, ChargeKind.Special)],
            ImmutableDictionary<ChargeKind, decimal>.Empty.Add(ChargeKind.Special, 0.1m));
        var tree = schema.Read(model);
        var screen = tree.ForDisplay(Japanese);
        var total = Offer.StructureFields.Total.Source;
        var lines = Offer.StructureFields.Lines.Source;
        var rates = Offer.StructureFields.Rates.Source;
        Check(screen.Root!.Children.Select(n => n.Name).SequenceEqual(["明細", "料率", "合計税額", "合計商品代"]));
        var first = screen.Root.Children[0].Children.Single();
        Check(first.Name == "0" && first.GetSourcePath()[1].Key is 7);
        Check(first.Children.Last().Text == "特別");
        var entry = screen.Root.Children[1].Children.Single();
        Check(entry.Children.Select(n => n.Text).SequenceEqual(["特別", "0.1"]));
        Check(screen.Values.Last().GetSourcePath().ToString() == "$.Total.Net");
        Check(tree.ForDisplay(Japanese with { UICulture = Fr }).Values.Last().Name == "Total/Montant");

        var separate = Japanese.WithMember(total, new() { Flatten = false })
            .WithMember(lines, new() { CollectionDisplay = StructureCollectionDisplay.Original })
            .WithMember(rates, new() { CollectionDisplay = StructureCollectionDisplay.Original });
        var original = tree.ForDisplay(separate).Root!.Children;
        Check(original[0].Children.Single().Name == "7" && original[1].Children.Single().Name == "特別");
        Check(original[2].Name == "合計" && original[2].Children.Count == 2);
        var fixedJoin = Japanese.WithMember(total, new() { FlattenSeparator = "・" });
        Check(tree.ForDisplay(fixedJoin).Values.Last().Name == "合計・商品代");
        var localized = Japanese.WithMember(total, new()
        {
            Flatten = true, FlattenSeparator = "-", FlattenSeparatorProvider = ui => ui.Name == "ja-JP" ? "の" : null
        });
        Check(tree.ForDisplay(localized).Values.Last().Name == "合計の商品代");
        Check(tree.ForDisplay(localized with { UICulture = Fr }).Values.Last().Name == "Total-Montant");
        Check(tree.ForDisplay(Japanese).Values.Last().Name == "合計商品代" && Estimate.Reads == 3);
    }

    private sealed record RecursiveGroup(int Id, [property: StructureDisplay(Flatten = true)] RecursiveGroup? Next);
    private sealed record ComputedKeys(
        [property: StructureDisplay(CollectionDisplay = StructureCollectionDisplay.List)] ImmutableArray<RecursiveGroup> Items);

    private static void VerifyEffectiveShapes()
    {
        // 表示のために単一値の列挙や構造展開を要求しない。固定 ID の指定後も格納値を保つ。
        // Displaying a scalar must preserve its stored value without expanding or enumerating it, even with a fixed ID.
        var input = new AtomicSeries([7, 8], [ChargeKind.Special]);
        foreach (var schema in new[] { AtomicSeries.StructureSchema, StructureSchema.From<AtomicSeries>("series") })
        {
            var items = schema.GetField<IEnumerable<int>>(nameof(AtomicSeries.Items));
            var pinned = schema.WithFieldId(items, "values");
            // 配列全体が単一値なら内部の列挙値を表示しないため、その翻訳は不要。
            // An array treated as one scalar needs no translations for the individual enum values inside.
            Check(schema.GetMissingTranslations(Fr).Count == 0 && pinned.GetMissingTranslations(Fr).Count == 0);
            Check(ReferenceEquals(input.Items, pinned.Select(items).Read(input).Values.Single().Value));
        }

        // 親へ戻る宣言でも定義をたどり直さず、登録したキーで一覧表示できる。
        // The registered key lets a recursive list display its elements without revisiting the declaration.
        var computed = StructureSchema.From<ComputedKeys>("computed", rules =>
            rules.For<RecursiveGroup>().KeyBy(x => x.Id));
        Check(computed.IsRecursive);
        var node = computed.Read(new([new(7, null)])).ForDisplay(Japanese).Root!.Children.Single().Children.Single();
        Check(node.Name == "0" && node.GetSourcePath()[1].Key is 7);

        Reject(() => StructureSchema.From<ComputedKeys>("positional"));
        Reject(() => StructureSchema.From<Offer>("scalar", rules => rules.For<Estimate>().AsScalar()));
        Reject(() => StructureSchema.From<Offer>("list", rules =>
            rules.For<Offer>().Member(x => x.Lines).Elements<Charge>().Positional()));
        Reject(() => StructureSchema.From<Offer>("map", rules =>
            rules.For<Offer>().Member(x => x.Rates).AsScalar()));
        Reject(() => StructureSchema.Define<Charge>("manual", builder =>
            builder.WithDisplayDefaults(new() { Flatten = true }).Scalar(nameof(Charge.Id), x => x.Id)));

        static void Reject(Action define)
        {
            try { define(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("定義時に実際の構造に合わない表示指定を拒否してください。");
        }
    }

    private static void VerifyResources()
    {
        var freight = new StructureResourceKey(typeof(EstimateLabels), nameof(EstimateLabels.Freight));
        var absent = new StructureResourceKey(typeof(Part), nameof(EstimateLabels.Freight));
        foreach (var schema in new[] { Part.StructureSchema, StructureSchema.From<Part>("parts") })
        {
            Check(schema.IsRecursive && schema.GetMissingTranslations(Ja).Count == 0);
            Check(schema.GetMissingTranslations(Fr, freight, absent).SequenceEqual([freight, absent]));
            Check(EstimateLabels.Reads == 0);
        }

        var keys = new[] { freight };
        var manual = StructureSchema.Define<Estimate>("manual", b =>
        {
            b.WithDisplayDefaults(new() { Hidden = true }, keys)
                .Scalar(nameof(Estimate.Shipping), x => x.Shipping, label: freight.GetString);
            b.Scalar(nameof(Estimate.Amount), x => x.Amount);
        });
        keys[0] = absent;
        Check(manual.GetMissingTranslations(Fr).Single() == freight && manual.GetMissingTranslations(Ja).Count == 0);
        var tree = manual.Read(new(10m, 2m, 1m));
        Check(tree.ForDisplay(Japanese).Values.Single().Name == nameof(Estimate.Amount));
        Check(tree.ForDisplay(Japanese with { UseDefaultPlacement = false }).Values.Last().Name == "送料");
    }

    private static void Check(bool valid, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!valid) throw new InvalidOperationException($"表示の既定値と翻訳の検証 {line}");
    }
}

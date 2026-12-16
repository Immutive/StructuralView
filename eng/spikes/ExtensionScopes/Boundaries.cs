using Immutive.StructuralView;

internal static class Boundaries
{
    private sealed record Import(Order Order);
    private sealed record Store(Address Home, Address Office);
    private sealed record Destinations(Store Primary, Store Secondary);

    internal static void Check()
    {
        NullableGroups();
        Composition();
        Console.WriteLine("値型の null、定義の使い回し、別の追加 ID、入力の変換、選択の境界を確認しました。");
    }

    private static void NullableGroups()
    {
        var zone = StructureSchema.Define<Zone>("zone", b => b.Scalar("Number", x => x.Number));
        var manual = StructureSchema.Define<Shipment>("shipment", b => b.Group("Destination", x => x.Destination, zone));
        string? saved = null;
        foreach (var source in new[] { Shipment.StructureSchema, manual, StructureSchema.From<Shipment>("shipment") })
        {
            int calls = 0;
            var quote = source.ExtendAll<Zone>("quote", b =>
                b.Scalar("Cost", x => { calls++; return x.Number * 100; }));
            var selected = quote.Select(quote.GetField<int>("Destination", "Cost"));
            Require(selected.Read(new(null)).Values.Single().Status == StructureValueStatus.NullAncestor);
            Require(calls == 0);
            Require(selected.Read(new(new(3))).Values.Single().Value is 300);
            Require(calls == 1);
            var group = source.GetGroup<Zone>("Destination");
            var shared = source.ExtendShared(group.Definition, "quote", "Cost", x => x.Number * 100, out var cost);
            Require(shared.Select(group.Get(cost)).Read(new(new(2))).Values.Single().Value is 200);
            saved ??= selected.SaveSelection();
            Require(shared.RestoreSelection(saved).Read(new(new(4))).Values.Single().Value is 400);
            var derived = source.Transform(group, schema => schema.ExtendRoot(b => b.Scalar("Cost", x => x.Number * 100)));
            Require(derived.Read(new(new(5))).Values.Any(v => v.Value is 500));
            Require(derived.Read(new(null)).Values.Single().Value is null);
            Reject<ArgumentException>(() => source.ExtendAll<Zone>("quote", b => b.Scalar("Number", x => x.Number)));
        }
    }

    private static void Composition()
    {
        static StructureSchema<Address> Define() =>
            StructureSchema.Define<Address>("address", b => b.Scalar("Zone", x => x.Zone));
        var shared = Define();
        var other = Define();
        var definition = StructureSchema.Define<Order>("orders", b =>
        {
            b.Group("Shipping", x => x.Shipping, shared);
            b.Group("Billing", x => x.Billing, shared);
            b.Group("Registered", x => x.Registered, other);
        });

        var order = new Order(new(1), new(2), new(3));
        int builds = 0, maps = 0;
        var mounted = definition.Extend("returns", b =>
        {
            builds++;
            b.Group("Return", x => x.Registered, shared);
        });
        var mapped = mounted.MapSource<Import>(i => { maps++; return i.Order; });
        var quote = mapped.ExtendAll<Address>("quote", b =>
        {
            builds++;
            b.Scalar("Cost", a => a.Zone * 100);
            b.Scalar("Tax", a => a.Zone * 10);
        });
        Require(builds == 2 && maps == 0);
        var values = quote.Read(new(order)).Values.ToArray();
        Require(values.Count(v => v.Path[^1].MemberId == "Cost") == 3);
        Require(values.Count(v => v.Path[^1].MemberId == "Tax") == 3);
        Require(!values.Any(v => v.Path[0].MemberId == "Return" && v.Path[^1].MemberId == "Cost"));
        Require(builds == 2 && maps == 1);
        var selected = quote.Select(quote.GetField<int>("Shipping", "Cost"));
        Reject<InvalidOperationException>(() => selected.ExtendAll<Address>("fees", b => b.Scalar("Fee", x => x.Zone)));
        Reject<ArgumentException>(() => quote.ExtendAll<Address>("fees", b => b.Scalar("Cost", x => x.Zone)));
        Reject<ArgumentException>(() => definition.ExtendAll<Address>("quote", _ => { }));
        Reject<ArgumentException>(() => definition.ExtendAll<Address>("quote", b => b.Scalar("auto:s:cost", x => x.Zone)));
        var renamed = mapped.ExtendAll<Address>("fees", b => b.Scalar("Cost", a => a.Zone * 100));
        Reject<StructureSelectionRestoreException>(() => renamed.RestoreSelection(selected.SaveSelection()));

        var store = StructureSchema.Define<Store>("store", b =>
        {
            b.Group("Home", x => x.Home, shared);
            b.Group("Office", x => x.Office, other);
        });
        var destinations = StructureSchema.Define<Destinations>("destinations", b =>
        {
            b.Group("Primary", x => x.Primary, store);
            b.Group("Secondary", x => x.Secondary, store);
        });
        var homes = destinations.ExtendShared(shared, "quote", "Cost", a => a.Zone * 100, out var cost);
        var primary = destinations.GetGroup<Store>("Primary");
        var home = store.GetGroup<Address>("Home");
        var input = new Destinations(new(new(1), new(2)), new(new(3), new(4)));
        Require(homes.Select(primary.GroupOf(home).Get(cost)).Read(input).Values.Single().Value is 100);
        Require(homes.Read(input).Values.Count(v => v.Path[^1].MemberId == "Cost") == 2);

        StructureField<Destinations, int> postage = null!, tax = null!;
        var extras = destinations.Extend(primary.GroupOf(home), "post", b =>
        {
            postage = b.Scalar("Postage", x => x.Primary.Home.Zone * 200);
            tax = b.Scalar("Tax", x => x.Primary.Home.Zone * 20);
        });
        var direct = extras.Select(tax, postage);
        var restored = extras.RestoreSelection(direct.SaveSelection());
        Require(direct.Read(input).Values.Select(v => v.Value).SequenceEqual([20, 200]));
        var original = direct.Read(input);
        var updated = direct.Read(input with { Primary = new(new(2), new(2)) });
        var changes = direct.CompareTrees(original, updated).Changes.ToArray();
        Require(changes.Length == 2 && changes.All(c => original.TryGetNode(c.Path, out _)));
        Require(original.Values.Select(v => v.Path).SequenceEqual(restored.Read(input).Values.Select(v => v.Path)));
        var zone = extras.GetField<int>("Primary", "Home", "Zone");
        Require(extras.Select(postage, zone).Read(input).Values.Select(v => v.Value).SequenceEqual([200, 1]));
    }

    private static void Require(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? test = null)
    {
        if (!ok) throw new Exception(test);
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception(typeof(T).Name + " が必要です。");
    }
}

internal readonly record struct Zone(int Number);
[GenerateStructureSchema("shipment")]
internal sealed record Shipment(Zone? Destination);

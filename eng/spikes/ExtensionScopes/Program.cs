using Immutive.StructuralView;

if (args.Contains("--measure")) { Measurements.Run(); return; }

Boundaries.Check();
Metadata.Check();
ScopeRegressions.Check();
Addresses();
Mutual();
var explicitParts = StructureSchema.Define<Part>("part", b =>
{
    b.Scalar("Id", x => x.Id);
    b.Scalar("Quantity", x => x.Quantity);
    b.RepeatSelf("Children", x => x.Children, x => x.Id);
});
string? saved = null;
foreach (var (name, source) in new[]
{
    ("生成", Part.StructureSchema), ("手書き", explicitParts), ("Reflection", StructureSchema.From<Part>("part"))
})
{
    saved = Parts(name, source, saved);
}

static void Mutual()
{
    var branch = StructureSchema.From<Branch>("branch");
    var before = new Branch(1, new(2, new(3, null)));
    var all = branch.ExtendAll<Branch>("quote", b => b.Scalar("Cost", x => x.Id * 100));
    var shared = branch.ExtendShared(branch, "quote", b => b.Scalar("Cost", x => x.Id * 100));
    foreach (var schema in new[] { all, shared })
    {
        Check(schema.Read(before).Values.Where(v => v.Path[^1].MemberId == "Cost")
            .Select(v => (int)v.Value!).Order().SequenceEqual([100, 300]));
        RoundTrip(schema);
    }
    Console.WriteLine("相互再帰する Branch → Link → Branch で同じ型の 2 か所に適用。");
}

static void Addresses()
{
    static StructureSchema<Address> AddressDefinition() =>
        StructureSchema.Define<Address>("address", b => b.Scalar("Zone", x => x.Zone));
    var shared = AddressDefinition();
    var separate = AddressDefinition();
    var orders = StructureSchema.Define<Order>("orders", b =>
    {
        b.Group("Shipping", x => x.Shipping, shared);
        b.Group("Billing", x => x.Billing, shared);
        b.Group("Registered", x => x.Registered, separate);
    });
    var shipping = orders.GetGroup<Address>("Shipping");
    var billing = orders.GetGroup<Address>("Billing");
    var registered = orders.GetGroup<Address>("Registered");
    var before = new Order(new(1), new(2), new(3));
    var after = new Order(new(2), new(3), new(4));
    int calls = 0;
    int Price(Address a) { calls++; return a.Zone * 100; }
    var all = orders.ExtendAll<Address>("quote", b => b.Scalar("Cost", Price));
    var pair = orders.ExtendShared(shipping.Definition, "quote", "Cost", Price, out var cost);
    var one = orders.Extend(shipping, "quote", b => b.Scalar("Cost", x => Price(x.Shipping)));
    Check(calls == 0);
    Check(Amounts(orders).Length == 0);
    Check(Amounts(all).Order().SequenceEqual([100, 200, 300]));
    Check(Amounts(pair).Order().SequenceEqual([100, 200]));
    Check(Amounts(one).SequenceEqual([100]));
    Check(calls == 6);
    int[] Amounts(StructureSchema<Order> schema) => schema.Read(before).Values
        .Where(v => v.Path[^1].MemberId == "Cost").Select(v => (int)v.Value!).ToArray();

    var direct = one.GetField<int>("Shipping", "Cost");
    var single = one.Select(direct);
    var recovered = one.RestoreSelection(single.SaveSelection());
    var delta = single.Compare(before, after).Changes.Single();
    Check(delta is { Before.Value: 100, After.Value: 200 });
    Check(delta.Path.Equals(recovered.Compare(before, after).Changes.Single().Path));
    Check(single.Read(before with { Shipping = null! }).Values.Single().Status == StructureValueStatus.NullAncestor);
    Reject(() => one.Select(direct, direct));
    var selected = pair.Select(shipping.Get(cost), billing.Get(cost));
    Check(selected.Compare(before, after).Changes.Count() == 2);
    var restored = all.RestoreSelection(selected.SaveSelection());
    Check(Amounts(restored).SequenceEqual([100, 200]));
    Check(pair.GetField<int>("Shipping", "Cost") is not null);
    Check(pair.GetDescendants().Count(f => f.MemberId == "Cost") == 2);
    Check(pair.Select(shipping.Get(cost)).Read(before with { Shipping = null! })
        .Values.Single().Status == StructureValueStatus.NullAncestor);
    RoundTrip(pair);
    Reject(() => pair.Select(registered.Get(cost)));
    Reject(() => all.Select(shipping.Get(cost)));
    Reject(() => orders.ExtendShared(AddressDefinition(), "quote", b => b.Scalar("Cost", Price)));
    Reject(() => orders.ExtendAll<Part>("quote", b => b.Scalar("Cost", x => x.Quantity)));
    Reject(() => pair.ExtendShared(separate, "quote", b => b.Scalar("Cost", Price)));
    var both = pair.ExtendShared(separate, "other", b => b.Scalar("Cost", Price));
    Check(Amounts(both).Order().SequenceEqual([100, 200, 300]));
    RoundTrip(both);
    Console.WriteLine("住所の金額を型で 3 か所、共有定義で 2 か所、配送先だけに 1 か所。元の定義は 0 か所。");
}

static string Parts(string name, StructureSchema<Part> parts, string? saved)
{
    int calls = 0;
    int Price(Part p) { calls++; return p.Quantity * 100; }
    var before = new Part(1, 1, [new(2, 2, [new(3, 3, []), new(4, 6, [])])]);
    var after = new Part(1, 1, [new(2, 2, [new(4, 6, []), new(3, 5, [])])]);
    var children = parts.GetRepeat<Part>("Children");
    var nested = children.Element.GetRepeat<Part>("Children");
    var grandchild = children.ByKey(2).Repeat(nested).ByKey(3);
    var quote = parts.ExtendAll("quote", "Cost", (Part p) => Price(p), out var cost);
    var selected = quote.Select(grandchild.Get(cost));
    var restored = quote.RestoreSelection(saved ?? selected.SaveSelection());
    Check(calls == 0);
    var change = restored.Compare(before, after).Changes.Single();
    Check(change is { Kind: StructureChangeKind.Modified, Before.Value: 300, After.Value: 500 });
    Check(calls == 2 && change.Path.Count(s => s.Kind == StructurePathSegmentKind.Key) == 2);
    Check(quote.Select(cost).Read(before).Values.Single().Value is 100);
    Check(Amounts(quote).Order().SequenceEqual([100, 200, 300, 600]));
    var level = parts.Extend(children.All().Repeat(nested), "quote", b => b.Scalar("Cost", Price));
    Check(Amounts(level).SequenceEqual([300, 600]));
    var root = parts.Extend("quote", b => b.Scalar("Cost", Price));
    Check(Amounts(root).SequenceEqual([100]));
    int[] Amounts(StructureSchema<Part> schema) => schema.Read(before).Values
        .Where(v => v.Path[^1].MemberId == "Cost").Select(v => (int)v.Value!).ToArray();
    var local = parts.ExtendRoot(b => b.Scalar("Cost", Price));
    Check(Amounts(local).SequenceEqual([100]));
    var order = StructureSchema.Define<Part[]>("parts", b => b.Repeat("Items", x => x, x => x.Id, local));
    Check(order.Read([before, before with { Id = 7 }]).Values.Count(v => v.Path[^1].MemberId == "Cost") == 2);
    var shared = parts.ExtendShared(parts, "quote", "Cost", Price, out var sameCost);
    Check(Amounts(shared).Order().SequenceEqual([100, 200, 300, 600]));
    Check(shared.Select(grandchild.Get(sameCost)).Read(before).Values.Single().Value is 300);
    var derived = local.ExtendShared(parts, "extra", b => b.Scalar("Other", Price));
    Check(derived.Read(before).Values.Count(v => v.Path[^1].MemberId == "Other") == 3);
    RoundTrip(local);
    RoundTrip(shared);
    RoundTrip(quote);
    Console.WriteLine($"{name}　部品ツリー全体に金額を追加。孫 3 の選択を復元し、並べ替え後も 300 → 500。");
    return saved ?? selected.SaveSelection();
}

static void RoundTrip<T>(StructureSchema<T> schema)
{
    var snapshot = schema.ExportStructure(t => t.Name);
    Check(snapshot.Compare(StructureDefinitionSnapshot.FromJson(snapshot.ToJson())).Count == 0);
}

static void Reject(Action action)
{
    try { action(); }
    catch (ArgumentException) { return; }
    throw new Exception("ArgumentException が必要です。");
}

static void Check(bool result, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(result))] string? test = null)
{
    if (!result) throw new Exception(test);
}

internal sealed record Order(Address Shipping, Address Billing, Address Registered);
internal sealed record Address(int Zone);
[GenerateStructureSchema("part")]
internal sealed record Part([property: StructureSchemaKey] int Id, int Quantity, Part[] Children);
internal sealed record Branch(int Id, Link? Child);
internal sealed record Link(int Code, Branch? Parent);

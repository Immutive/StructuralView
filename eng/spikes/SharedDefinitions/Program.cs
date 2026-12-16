using Immutive.StructuralView;

var region = StructureSchema.Define<Region>("region", b =>
{
    b.Scalar("Country", x => x.Country);
    b.Scalar("Zone", x => x.Zone);
});
var manual = StructureSchema.Define<Address>("address", b =>
{
    b.Scalar("City", x => x.City);
    b.Group("Region", x => x.Region, region);
});
foreach (var (provider, address, order) in new[]
{
    ("生成", Address.StructureSchema, Order.StructureSchema),
    ("手書き", manual, Pair(manual)),
    ("Reflection", StructureSchema.From<Address>("address"), StructureSchema.From<Order>("order"))
})
{
    Console.WriteLine(provider);
    OnePlacement(order);
    SharedPlacements(address);
    Reuse(address);
}

Recursion();
Console.WriteLine("検証完了");

static StructureSchema<Order> Pair(StructureSchema<Address> shared)
    => StructureSchema.Define<Order>("order", b =>
    {
        b.Group("Shipping", x => x.Shipping, shared);
        b.Group("Billing", x => x.Billing, shared);
    });

static void OnePlacement(StructureSchema<Order> source)
{
    var shipping = source.GetGroup<Address>("Shipping");
    var city = source.GetField<string>("Shipping", "City");
    var billing = source.GetField<string>("Billing", "City");
    var before = new Order(new(7, "Paris"), new(8, "Paris"));
    var after = new Order(new(7, "PARIS"), new(8, "PARIS"));
    int calls = 0;
    var revised = source.WithComparer(city, StringComparer.OrdinalIgnoreCase, "case")
        .WithFormat(city, (s, _) => "配送先 " + s)
        .Transform(shipping, child =>
        {
            calls++;
            return child.Extend(b => b.Scalar("Note", x => x.Region.Zone));
        });
    Check(calls == 1 && before.Shipping.Reads == 0 && before.Billing.Reads == 0);
    Check(city.Info.Id != billing.Info.Id);
    Check(!source.GetDescendants().Any(f => f.MemberId == "Note"));
    Check(revised.GetDescendants().Count(f => f.MemberId == "Note") == 1);
    var comparison = revised.Compare(before, after);
    Check(comparison.Changes.Single().Path is [{ MemberId: "Billing" }, { MemberId: "City" }]);
    var display = comparison.Before.ForDisplay(new());
    Check(display.Values.Single(v => v.Text == "配送先 Paris").GetSourcePath().Equals(
        comparison.Before.Values.Single(v => v.Path is [{ MemberId: "Shipping" }, { MemberId: "City" }]).Path));
    Check(display.Values.Single(v => v.Text == "Paris").GetSourcePath() is [{ MemberId: "Billing" }, _]);
    Check(display.Values.Single(v => v.Name == "Note").GetSourcePath() is [{ MemberId: "Shipping" }, _]);
    _ = comparison.Changes.ToArray();
    _ = comparison.After.Values.ToArray();
    Check(new[] { before.Shipping, before.Billing, after.Shipping, after.Billing }.All(x => x.Reads == 1));
    Console.WriteLine("  配送先だけの拡張・書式・比較規則、配置ごとの取得 1 回");
}

static void SharedPlacements(StructureSchema<Address> source)
{
    var shared = source.Extend(b => b.Scalar("Note", x => x.Region.Zone));
    var separate = StructureSchema.From<Address>(source.Id);
    var placed = StructureSchema.Define<Locations>("locations", b =>
    {
        b.Group("Shipping", x => x.Shipping, shared);
        b.Group("Billing", x => x.Billing, shared);
        b.Repeat("Other", x => x.Other, x => x.Id, separate);
    });
    var same = new Address(7, "Paris");
    var tree = placed.Read(new(same, same, [new(8, "Lyon")]));
    var notes = tree.Values.Where(x => x.Path[^1].MemberId == "Note").ToArray();
    Check(notes.Length == 2 && notes.Any(v => v.Path[0].MemberId == "Shipping")
        && notes.Any(v => v.Path[0].MemberId == "Billing"));
    Check(tree.Values.Count(v => v.Path[^1].MemberId == "City") == 3 && same.Reads == 2);
    var other = placed.GetRepeat<Address>("Other");
    Reject<ArgumentException>(() => placed.Transform(other, _ => shared));
    var all = placed.Transform(other, item => item.Extend(b => b.Scalar("Note", x => x.Region.Zone)));
    Check(placed.GetDescendants().Count(f => f.MemberId == "Note") == 2);
    Check(all.GetDescendants().Count(f => f.MemberId == "Note") == 3);
    var revised = all.Read(new(same, same, [new(8, "Lyon")]));
    Check(revised.Values.Single(v => v.Path is [{ MemberId: "Other" }, { Key: 8 }, { MemberId: "Note" }]).Value is "EU");
    Console.WriteLine("  同じ定義を置いた 2 箇所と、別定義も含めて指定した 3 箇所を区別");
}

static void Reuse(StructureSchema<Address> source)
{
    var city = source.GetField<string>("City");
    var address = source.WithFormat(city, (s, _) => "都市 " + s);
    var extended = address.Extend(b => b.Scalar("Note", x => x.Region.Zone));
    var transformed = address.Transform(address.GetGroup<Region>("Region"),
        child => child.Without(child.GetField<string>("Country")));
    foreach (var (name, child, count, text) in new[]
    {
        ("元の定義", source, 3, "Paris"), ("Extend", extended, 4, "都市 Paris"), ("Transform", transformed, 2, "都市 Paris")
    })
    {
        foreach (var placement in Enum.GetValues<Placement>())
        {
            var placed = Place(child, placement, x => x.Id);
            var a = new Address(7, "Paris");
            var tree = placed.Read([a]);
            var values = tree.Values.ToArray();
            Check(values.Length == count);
            Check(values.Any(v => v.Path[^1].MemberId == "Note") == (child == extended));
            Check(values.Any(v => v.Path[^1].MemberId == "Country") == (child != transformed));
            var path = tree.ForDisplay(new()).Values.Single(v => v.Text == text).GetSourcePath();
            Check(placement switch
            {
                Placement.Group => path is [{ MemberId: "One" }, { MemberId: "City" }],
                Placement.Repeat => path is [{ MemberId: "Many" }, { Index: 0 }, { MemberId: "City" }],
                _ => path is [{ MemberId: "Many" }, { Key: 7 }, { MemberId: "City" }]
            });
            Check(a.Reads == 1 && a.KeyReads == (placement == Placement.KeyedRepeat ? 1 : 0));
            if (placement != Placement.KeyedRepeat) continue;
            var other = new Address(8, "Lyon");
            var before = new Address(7, "Paris");
            var after = new Address(7, "Tours");
            var comparison = placed.Compare([before, other], [other, after]);
            var changes = comparison.Changes.ToArray();
            Check(changes.Length == 2 && changes.Single(x => x.Kind == StructureChangeKind.Modified).Path.Equals(path));
            Check(changes.Single(x => x.Kind == StructureChangeKind.Reordered).Path is [{ MemberId: "Many" }]);
            Check(before.Reads == 1 && after.Reads == 1 && other.Reads == 2);
            Check(before.KeyReads == 1 && after.KeyReads == 1 && other.KeyReads == 2);
            var many = placed.GetRepeat<Address>("Many");
            var selected = placed.Select(many.ByKey(7).Get(city));
            var selectedTree = selected.Read([other, after]);
            Check(selectedTree.Values.Single().Value is "Tours");
            Check(selectedTree.Values.Single().Path.Equals(path));
            Check(before.Reads == 1 && after.Reads == 2 && other.Reads == 2);
            Check(before.KeyReads == 1 && after.KeyReads == 2 && other.KeyReads == 3);
        }
        Console.WriteLine($"  {name} を Group、位置とキーで照合する Repeat に配置");
    }
    int maps = 0;
    var mapped = address.MapSource<Label>(x => { maps++; return x.Destination; });
    var independent = address.Extend("extra", b => b.Scalar("Note", x => x.Region.Zone));
    foreach (var placement in Enum.GetValues<Placement>())
    {
        Reject<NotSupportedException>(() => Place(independent, placement, x => x.Id));
        Reject<NotSupportedException>(() => Place(mapped, placement, x => x.Destination.Id));
        Reject<InvalidOperationException>(() => Place(address.Select(city), placement, x => x.Id));
    }
    Check(maps == 0);
    var label = mapped.Read(new(new(7, "Paris")));
    Check(label.Values.Count() == 3 && label.ForDisplay(new()).Values.Any(v => v.Text == "都市 Paris") && maps == 1);
    Check(independent.Read(new(7, "Paris")).Values.Count() == 4);
    Console.WriteLine("  追加 ID 付き Extend・MapSource・Select の子への配置を拒否");
}

static StructureSchema<T[]> Place<T>(StructureSchema<T> child, Placement placement, Func<T, int> key)
    => StructureSchema.Define<T[]>("locations", b =>
    {
        if (placement == Placement.Group) b.Group("One", x => x[0], child);
        else if (placement == Placement.Repeat) b.Repeat("Many", x => x, child);
        else b.Repeat("Many", x => x, key, child);
    });

static void Recursion()
{
    var manual = StructureSchema.Define<Part>("part", b =>
    {
        b.Scalar("Id", x => x.Id);
        b.Scalar("Quantity", x => x.Quantity);
        b.RepeatSelf("Children", x => x.Children, x => x.Id);
    });
    var reflected = StructureSchema.From<Part>("part");
    var input = new Part(1, [new Part(2, [])]);
    foreach (var (provider, schema, expected) in new[]
    {
        ("生成", Part.StructureSchema, 2), ("手書き", manual, 2), ("Reflection", reflected, 1)
    })
    {
        Check(schema.IsRecursive);
        Reject<InvalidOperationException>(() => schema.GetDescendants().ToArray());
        Check(schema.GetDescendants(maxDepth: 4).Any());
        var children = schema.GetRepeat<Part>("Children");
        var key = children.Element.GetField<int>("Id");
        var value = schema.Select(children.ByKey(2).Get(key)).Read(input).Values.Single();
        Check(value.Value is 2 && value.Path is [{ MemberId: "Children" }, { Key: 2 }, { MemberId: "Id" }]);
        int calls = 0;
        Reject<NotSupportedException>(() => schema.Transform(children, x => { calls++; return x; }));
        Check(calls == 0);
        var extended = schema.Extend(b => b.Scalar("Double", x => x.Id * 2));
        var added = extended.Read(input).Values.Where(x => x.Path[^1].MemberId == "Double").ToArray();
        Check(added.Length == expected && added.Single(x => x.Path.Count == 1).Value is 2);
        if (expected == 2)
            Check(added.Single(x => x.Path is [_, { Key: 2 }, _]).Value is 4);
        CostAtEachLevel(provider, schema, expected == 2);
        CostForGrandchildren(provider, schema);
        var cyclic = new Part(1, new Part[1]);
        cyclic.Children[0] = cyclic;
        Reject<InvalidOperationException>(() => schema.Read(cyclic).Values.ToArray());
        Console.WriteLine($"自己参照（{provider}）の親と子の追加項目は計 {added.Length} 件");
    }
    var mutual = StructureSchema.From<Branch>("branch");
    Check(mutual.IsRecursive && mutual.GetDescendants(maxDepth: 4).Any());
    var branch = new Branch(1, new(2, new(3, null)));
    Check(mutual.Read(branch).Values.Single(v => v.Path is
        [{ MemberId: "Child" }, { MemberId: "Parent" }, { MemberId: "Id" }]).Value is 3);
    Reject<NotSupportedException>(() => mutual.Without(mutual.GetField<int>("Id")));
    Console.WriteLine("相互再帰は Reflection で有限の入力を取得、Without を拒否");
}

// 部品 1、子部品 2、孫部品 3 の順にたどる。孫の数量だけを変える。
static void CostAtEachLevel(string provider, StructureSchema<Part> source, bool recursiveCost)
{
    static Part Parts(int quantity) => new(1, [new(2, [new(3, [], quantity)], 2)]);
    var before = Parts(3);
    var after = Parts(5);
    var children = source.GetRepeat<Part>("Children");
    var inline = source.Extend(b => b.Scalar("Cost", x => x.Quantity * 100));
    var root = source.Extend("quote", b => b.Scalar("Cost", x => x.Quantity * 100));
    var direct = source.Extend(children, "quote", b => b.Scalar("Cost", x => x.Quantity * 100));
    Check(!source.GetDescendants(maxDepth: 5).Any(f => f.MemberId == "Cost"));
    Verify("通常", inline, recursiveCost ? [100, 200, 300] : [100]);
    Verify("追加 ID", root, [100]);
    Verify("子一覧と追加 ID", direct, [200]);
    var placed = Place(inline, Placement.Group, x => x.Id);
    Check(placed.Read([before]).Values.Count(v => v.Path[^1].MemberId == "Cost") == (recursiveCost ? 3 : 1));
    Reject<NotSupportedException>(() => Place(root, Placement.Group, x => x.Id));
    Reject<NotSupportedException>(() => Place(direct, Placement.Group, x => x.Id));

    var items = inline.GetRepeat<Part>("Children");
    var sub = items.ByKey(2).Repeat(items.Element.GetRepeat<Part>("Children"));
    if (recursiveCost)
    {
        var cost = sub.Element.GetField<int>("Cost");
        var selected = inline.Select(sub.ByKey(3).Get(cost));
        var change = selected.Compare(before, after).Changes.Single();
        Check(change is { Kind: StructureChangeKind.Modified, Before.Value: 300, After.Value: 500 });
        Check(change.Path is [_, { Key: 2 }, _, { Key: 3 }, { MemberId: "Cost" }]);
        var restored = inline.RestoreSelection(selected.SaveSelection());
        Check(restored.Compare(before, after).Changes.Single().Path.Equals(change.Path));
        Console.WriteLine($"  {provider} 孫だけの金額 {change.Before?.Value} → {change.After?.Value}");
    }
    else
    {
        Reject<ArgumentException>(() => sub.Element.GetField<int>("Cost"));
        Console.WriteLine($"  {provider} 孫の金額を選択できない");
    }

    void Verify(string name, StructureSchema<Part> schema, int[] expected)
    {
        var values = schema.Read(before).Values.Where(v => v.Path[^1].MemberId == "Cost")
            .OrderBy(v => v.Path.Count).Select(v => (int)v.Value!).ToArray();
        var changes = schema.Compare(before, after).Changes.Where(c => c.Path[^1].MemberId == "Cost").ToArray();
        var fields = schema.GetDescendants(maxDepth: 5).Count(f => f.MemberId == "Cost");
        Check(values.SequenceEqual(expected) && fields == expected.Length);
        if (expected.Length == 3)
            Check(changes is [{ Kind: StructureChangeKind.Modified, Before.Value: 300, After.Value: 500 }]);
        else Check(changes.Length == 0);
        Console.WriteLine($"  {provider} {name} 金額 {string.Join("/", values)}、金額の変更 {changes.Length} 件、定義 {fields} 件");
    }
}

// 追加する階層と、実際に読む部品番号を別々に指定する。
static void CostForGrandchildren(string provider, StructureSchema<Part> source)
{
    static Part Parts(int quantity) => new(1,
        [new(2, [new(3, [new(4, [], 4)], quantity), new(5, [], 6)], 2)]);
    var children = source.GetRepeat<Part>("Children");
    var nested = children.Element.GetRepeat<Part>("Children");
    var grandchildren = children.All().Repeat(nested);
    StructureField<Part, int> cost = null!;
    var quote = source.Extend(grandchildren, "quote", b =>
        cost = b.Scalar("Cost", x => x.Quantity * 100));
    var before = Parts(3);
    var after = Parts(5);
    var amounts = quote.Read(before).Values.Where(v => v.Path[^1].MemberId == "Cost").ToArray();
    Check(amounts.Select(v => v.Value).SequenceEqual([300, 600]));
    Check(amounts.All(v => v.Path.Count(s => s.Kind == StructurePathSegmentKind.Key) == 2));
    Check(!source.GetDescendants(maxDepth: 7).Any(f => f.MemberId == "Cost"));

    var chosen = children.ByKey(2).Repeat(nested).ByKey(3);
    var selected = quote.Select(chosen.Get(cost));
    var restored = quote.RestoreSelection(selected.SaveSelection());
    var change = restored.Compare(before, after).Changes.Single();
    Check(change is { Kind: StructureChangeKind.Modified, Before.Value: 300, After.Value: 500 });
    Check(change.Path.Equals(amounts[0].Path));
    Reject<ArgumentException>(() => source.Extend(children.ByKey(2).Repeat(nested), "quote",
        b => b.Scalar("Cost", x => x.Quantity * 100)));
    Console.WriteLine($"  {provider} 孫の階層だけに金額 300・600 を追加。部品 3 の選択を復元して 300 → 500 を比較");
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception(typeof(T).Name + " が必要です。");
}

static void Check(bool condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? test = null)
{
    if (!condition) throw new Exception(test);
}

internal enum Placement { Group, Repeat, KeyedRepeat }

[GenerateStructureSchema("order")]
internal sealed record Order(Address Shipping, Address Billing);
[GenerateStructureSchema("address")]
internal sealed class Address(int id, string city)
{
    internal int KeyReads;
    internal int Id { get { KeyReads++; return id; } }
    internal int Reads;
    public string City { get { Reads++; return city; } }
    public Region Region { get; } = new("FR", "EU");
}
internal sealed record Region(string Country, string Zone);
internal sealed record Label(Address Destination);
internal sealed record Locations(Address Shipping, Address Billing, Address[] Other);

[GenerateStructureSchema("part")]
internal sealed record Part([property: StructureSchemaKey] int Id, Part[] Children, int Quantity = 1);
internal sealed record Branch(int Id, Link? Child);
internal sealed record Link(int Code, Branch? Parent);

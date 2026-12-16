using Immutive.StructuralView;

var order = new Order(new Address(1), new Address(2), new Address(3));

StructureSchema<Address> MakeAddress() =>
    StructureSchema.Define<Address>("address", b => b.Scalar("Zone", a => a.Zone));

// 配送先と請求先は定義を共有。登録先には別の定義を作る。
var shared = MakeAddress();
var registered = MakeAddress();
var orders = StructureSchema.Define<Order>("orders", b =>
{
    b.Group("Shipping", o => o.Shipping, shared);
    b.Group("Billing", o => o.Billing, shared);
    b.Group("Registered", o => o.Registered, registered);
});

int Fee(Address a) => a.Zone * 100;
var shipping = orders.GetGroup<Address>("Shipping");

// 同じ注文定義から、適用範囲の異なる見積もりを作る。
var all = orders.ExtendAll<Address>("quote", b => b.Scalar("Fee", Fee));
var pair = orders.ExtendShared(shared, "quote", b => b.Scalar("Fee", Fee));
var one = orders.Extend(shipping, "quote", b => b.Scalar("Fee", o => Fee(o.Shipping)));

Print("型全体", all);
Print("共有定義", pair);
Print("配送先だけ", one);

void Print(string title, StructureSchema<Order> schema)
{
    Console.WriteLine(title);
    foreach (var item in schema.Read(order).Values)
        if (item.Path[^1].MemberId == "Fee")
            Console.WriteLine($"  {item.Path[0].MemberId}　{item.Value} 円");
}

record Address(int Zone);
record Order(Address Shipping, Address Billing, Address Registered);

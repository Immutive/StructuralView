using Immutive.StructuralView;

var order = new Order(new Address(1), new Address(2), new Address(3));
var fields = Order.StructureFields;

// この生成例では、3 つの住所がすべて同じ定義を共有する。
var quote = Order.StructureSchema.ExtendShared(
    fields.Shipping.Source.Definition, "quote", "Fee",
    a => a.Zone * 100, out var fee);

// 今回は配送先と請求先だけを選ぶ。登録先の料金は計算しない。
var selected = quote.Select(fields.Shipping.Get(fee), fields.Billing.Get(fee));
foreach (var value in selected.Read(order).Values)
    Console.WriteLine($"{value.Path}　{value.Value} 円");

[GenerateStructureSchema("orders")]
public sealed record Order(Address Shipping, Address Billing, Address Registered);
public sealed record Address(int Zone);

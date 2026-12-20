// Input: Rate per zone | 1 区域あたりの料金
// Try: Compare adding a fee to every address, two shared addresses or only the shipping address. | 料金の追加先を全住所、定義を共有する 2 住所、配送先だけの順で比べます。
using Immutive.StructuralView;

namespace Scenarios.Case13;

internal sealed record Address(int Zone);
internal sealed record Order(Address Shipping, Address Billing, Address Registered);

public static class Example
{
    public static string Run(int input)
    {
        static StructureSchema<Address> AddressSchema() =>
            StructureSchema.Define<Address>("address", b => b.Scalar(nameof(Address.Zone), a => a.Zone));

        // Registered uses the same type but a separate definition.
        // 登録住所だけは同じ型から別に作った定義を使う。
        var shared = AddressSchema();
        var orders = StructureSchema.Define("orders", (StructureBuilder<Order> b) =>
        {
            var destination = b.Group(nameof(Order.Shipping), x => x.Shipping, shared);
            b.Group(nameof(Order.Billing), x => x.Billing, shared);
            b.Group(nameof(Order.Registered), x => x.Registered, AddressSchema());
            return destination;
        }, out var shipping);
        int Fee(Address address) => address.Zone * input;
        var all = orders.ExtendAll<Address, int>("rate", "Fee", Fee, out _);
        var pair = orders.ExtendShared(shared, "rate", "Fee", Fee, out _);
        var one = orders.Extend(shipping, "rate", b => b.Scalar("Fee", x => Fee(x.Shipping)));

        var order = new Order(new(1), new(2), new(3));
        int[] Fees(StructureSchema<Order> schema) => schema.Read(order).Values
            .Where(v => v.Path.LastSegment?.MemberId == "Fee").Select(v => (int)v.Value!).Order().ToArray();
        var byType = Fees(all);
        var byDefinition = Fees(pair);
        var byPath = Fees(one);
        if (Fees(orders).Length != 0 || byType.Length != 3 || byDefinition.Length != 2 || byPath.Single() != input)
            throw new InvalidOperationException("The fee reached an unintended address.");
        return $"All [{string.Join(", ", byType)}]   Shared [{string.Join(", ", byDefinition)}]   Shipping [{byPath[0]}]";
    }
}

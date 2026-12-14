using Immutive.StructuralView;

namespace OrderExample;

[GenerateStructureView("shop")]
public sealed record Shop(Order Current, Order Previous, IReadOnlyList<Order> History);

[GenerateStructureView("part")]
public sealed record Part([property: StructureKey] int Id, decimal Price, IReadOnlyList<Part> Children);

[GenerateStructureView("reserved")]
public sealed record Reserved(string Fields, int StructureView, string Source, int Root0, int node0);

public sealed record Leaf(int Value);
public sealed record Shelf(Leaf Left, Leaf Right);
public sealed record Aisle(Shelf Left, Shelf Right);
public sealed record Depot(Aisle Left, Aisle Right);
[GenerateStructureView("stock")]
public sealed record Stock(Depot Left, Depot Right);

// C# の通常の静的プロパティが必要な場合は、同じ型の一部として定義できる。
public sealed partial record Customer(string Name);
public sealed partial record Customer
{
    public static StructureView<Customer> StructureView { get; } =
        Immutive.StructuralView.StructureView.Define<Customer>("customer", b => b.Scalar("Name", c => c.Name));
}

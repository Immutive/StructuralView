using Immutive.StructuralView;

sealed class OptionB
{
    private readonly SchemaStore<Order> store = new(Orders.TypeId);
    private readonly Func<int, SchemaStore<Order>.Step> tax;

    internal OptionB(bool buggy = false)
    {
        store.Source("line-v1", () => Orders.Source("line-v1"));
        store.Source("product-v1", () => Orders.Source("product-v1"));
        tax = store.Register<int>("tax-v1", (schema, rate) => Orders.AddTax(schema, rate, buggy));
    }

    internal string Save(string source, int key, int percent)
        => store.Save(source, schema => Orders.SelectTax(schema, key), tax(percent));

    internal StructureSchema<Order> Restore(string json) => store.Restore(json);
}

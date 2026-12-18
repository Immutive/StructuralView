namespace GeneratedSample
{
    using OrderExample;
    internal static class Rejected
    {
        internal static void Check(Order order)
        {
            var line = Order.StructureSchema.BeginEdit(order).Fields.Lines.ByKey(7);
            line.Quantity.Set("1");
            line.Id.Set(9);
            line.Subtotal.Set(10m);
        }
    }
}

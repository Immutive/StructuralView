namespace GeneratedSample
{
    using OrderExample;

    public static class Probe
    {
        public static void Run()
        {
            var price = Order.StructureFields.Lines.ByKey(7).UnitPrice;
            var schema = Order.StructureSchema.Select(price);
            if (!schema.Compare(OrderCase.Before(), OrderCase.After()).HasChanges)
                throw new InvalidOperationException("Order line selection");
        }
    }
}

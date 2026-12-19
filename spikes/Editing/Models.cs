namespace GeneratedSample
{
    [GenerateStructureSchema("interval"), GenerateStructureEdits]
    internal sealed class Interval
    {
        public int Start { get; }
        public int End { get; }

        public Interval(int start) : this(start, start + 1) { }

        [StructureConstructor]
        public Interval(int start, int end)
        {
            if (start >= end) throw new ArgumentOutOfRangeException(nameof(start));
            Start = start;
            End = end;
        }
    }

    [GenerateStructureSchema("hidden"), GenerateStructureEdits]
    internal sealed class Hidden
    {
        private readonly string token;
        public decimal Amount { get; }
        public Hidden(string token, decimal amount) => (this.token, Amount) = (token, amount);
        public bool Keeps(string value) => token == value;
        [StructureFactory]
        public static Hidden Update(Hidden original, decimal amount) => new(original.token, amount);
    }

    internal sealed record Address(string City);
    [GenerateStructureSchema("locations"), GenerateStructureEdits]
    internal sealed record Locations(Address Shipping, Address Billing);

    [GenerateStructureSchema("array"), GenerateStructureEdits]
    internal sealed record Basket(ImmutableArray<OrderExample.Line> Items);
}

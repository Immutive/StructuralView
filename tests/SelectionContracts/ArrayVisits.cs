using Immutive.StructuralView;

[GenerateStructureSchema("invoice")]
internal sealed record Invoice(InvoiceLine[] Lines);

internal sealed class InvoiceLine(int id, double price, double quantity)
{
    internal int Reads;
    public int Id { get { Reads++; return id; } }
    public double Price { get { Reads++; return price; } }
    public double Quantity { get { Reads++; return quantity; } }
}

internal static class ArrayVisits
{
    private struct Trace(int stopAt, Exception? failure = null)
        : IStructureValueVisitor, IStructureChangeVisitor
    {
        internal readonly List<string> Events = [];
        internal int Count;

        private bool Add(string text)
        {
            Events.Add(text);
            if (++Count != stopAt) return true;
            if (failure is not null) throw failure;
            return false;
        }

        public bool Enter(in StructureVisitPath path, StructureGroupKind kind) => Add($"+{kind} {path.ToPath()}");
        public bool Leave(in StructureVisitPath path, StructureGroupKind kind) => Add($"-{kind} {path.ToPath()}");
        public bool Value<T>(in StructureVisitPath path, T value)
            => Add(FormattableString.Invariant($"{path.ToPath()} {typeof(T).Name} {(object?)value ?? "null"}"));
        public bool Modified<T>(in StructureVisitPath path, T before, T after)
            => Add(FormattableString.Invariant($"{path.ToPath()} {typeof(T).Name} {before}→{after}"));
        public bool Structural(StructureChange change) => Add($"{change.Kind} {change.Path}");

        internal void Expect(params string[] expected)
        {
            if (Count != expected.Length || !Events.SequenceEqual(expected))
                throw new InvalidOperationException($"通知が異なります。{Count} 件 [{string.Join(", ", Events)}]");
        }
    }

    internal static void Check()
    {
        var schema = Invoice.StructureSchema;
        var lines = Invoice.StructureFields.Lines;
        Invoice before = new([new(7, 100, 2), new(8, 200, 1)]);
        Invoice after = new([new(7, 101, 2), new(8, 200, 3)]);
        Values(schema, before, "+Object $", "+Sequence $.Lines",
            "+Object $.Lines[0]", "$.Lines[0].Id Int32 7", "$.Lines[0].Price Double 100", "$.Lines[0].Quantity Double 2", "-Object $.Lines[0]",
            "+Object $.Lines[1]", "$.Lines[1].Id Int32 8", "$.Lines[1].Price Double 200", "$.Lines[1].Quantity Double 1", "-Object $.Lines[1]",
            "-Sequence $.Lines", "-Object $");
        if (before.Lines.Any(x => x.Reads != 3)) throw new InvalidOperationException("値を複数回取得しました。");
        Values(schema, new([before.Lines[0], null!]), "+Object $", "+Sequence $.Lines",
            "+Object $.Lines[0]", "$.Lines[0].Id Int32 7", "$.Lines[0].Price Double 100", "$.Lines[0].Quantity Double 2", "-Object $.Lines[0]",
            "$.Lines[1] InvoiceLine null", "-Sequence $.Lines", "-Object $");

        const string price = "$.Lines[0].Price Double 100→101";
        const string quantity = "$.Lines[1].Quantity Double 1→3";
        Compare(schema, before, after, price, quantity);
        Compare(schema, new([new(7, double.NaN, 0)]), new([new(7, double.NaN, -0d)]));
        Compare(schema, before, new([new(7, 101, 2)]), price, "Removed $.Lines[1]");
        Compare(schema, new([new(7, 100, 2)]), after, price, "Added $.Lines[1]");
        Compare(schema, new([null!, new(8, 200, 1)]), after, "Modified $.Lines[0]", quantity);
        var selected = schema.Select(lines.ByIndex(1).Quantity);
        Values(selected, before, "+Object $", "+Sequence $.Lines", "+Object $.Lines[1]",
            "$.Lines[1].Quantity Double 1", "-Object $.Lines[1]", "-Sequence $.Lines", "-Object $");
        Compare(selected, before, after, quantity);
        Compare(schema.Transform(lines, row => row.Without(lines.Price)), before, after, quantity);
        var byTens = EqualityComparer<double>.Create((x, y) => Math.Floor(x / 10) == Math.Floor(y / 10));
        Compare(schema.Transform(lines, row => row.WithComparer(lines.Price, byTens)), before, after, quantity);
        Compare(schema.WithKey(lines.Source, lines.Id), before, new([before.Lines[1], before.Lines[0]]), "Reordered $.Lines");

        // 最初の単価で停止または例外。数量も次の明細も取得しない。
        foreach (var error in new Exception?[] { null, new ArithmeticException() })
        {
            foreach (var line in before.Lines.Concat(after.Lines)) line.Reads = 0;
            var first = new Trace(5, error);
            try
            {
                if (schema.VisitValues(before, ref first) || error is not null)
                    throw new InvalidOperationException("単価で停止できません。");
            }
            catch (Exception e) when (ReferenceEquals(e, error)) { }
            first.Expect("+Object $", "+Sequence $.Lines", "+Object $.Lines[0]", "$.Lines[0].Id Int32 7", "$.Lines[0].Price Double 100");
            if (before.Lines is not [{ Reads: 2 }, { Reads: 0 }]) throw new InvalidOperationException("停止後に明細を読みました。");
            before.Lines[0].Reads = 0;
            var change = new Trace(1, error);
            try
            {
                if (schema.VisitChanges(before, after, ref change) || error is not null)
                    throw new InvalidOperationException("単価の変更で停止できません。");
            }
            catch (Exception e) when (ReferenceEquals(e, error)) { }
            change.Expect(price);
            if (before.Lines is not [{ Reads: 2 }, { Reads: 0 }] || after.Lines is not [{ Reads: 2 }, { Reads: 0 }])
                throw new InvalidOperationException("差分の停止後に明細を読みました。");
        }
    }

    private static void Values(StructureSchema<Invoice> schema, Invoice input, params string[] expected)
    {
        var trace = new Trace(int.MaxValue);
        if (!schema.VisitValues(input, ref trace)) throw new InvalidOperationException("配列の途中で停止しました。");
        trace.Expect(expected);
    }

    private static void Compare(StructureSchema<Invoice> schema, Invoice before, Invoice after, params string[] expected)
    {
        var trace = new Trace(int.MaxValue);
        if (!schema.VisitChanges(before, after, ref trace)) throw new InvalidOperationException("変更の通知が中断されました。");
        trace.Expect(expected);
    }
}

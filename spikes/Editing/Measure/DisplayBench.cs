using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Immutive.StructuralView;
using OrderExample;

internal static class DisplayBench
{
    public static void Run(bool full)
    {
        var style = new StructureStyle { DifferencesOnly = true, UseDefaultPlacement = false };
        foreach (int count in new[] { 50, 10_000 })
        {
            var lines = Enumerable.Range(1, count).Select(i => new Line(i, 100m, 1)).ToArray();
            var before = new Order(new(1200m), lines);
            var moved = lines.ToArray();
            (moved[0], moved[1]) = (moved[1], moved[0]);
            Check("single", [.. lines[..^1], lines[^1] with { Quantity = 2 }]);
            Check("move", moved);
            Check("mixed", [.. moved[..^1], moved[^1] with { Quantity = 2 }]);
            Check("replace", [.. lines[1..], new Line(count + 1, 100m, 1)]);
            Check("combined", [.. moved[..^2], new Line(count + 1, 100m, 1), moved[^1] with { Quantity = 2 }]);
            Check("reverse", lines.Reverse().ToArray());

            void Check(string scenario, Line[] next)
            {
                var after = before with { Lines = next };
                var samples = new List<(double Time, long Bytes)>[3] { new(), new(), new() };
                for (int i = -3; i < 11; i++)
                {
                    long start = Stopwatch.GetTimestamp();
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    var comparison = Order.StructureSchema.Compare(before, after);
                    int changes = comparison.Changes.Count();
                    Record(0);
                    var display = full ? comparison.ForDisplay(style) : comparison.ForReview(style);
                    Record(1);
                    int rows = display.EnumeratePairs().Count();
                    Record(2);
                    if (i == 10)
                    {
                        Console.WriteLine($"SIZE {count} {scenario} {rows}");
                        if (scenario == "move" && (full ? rows != count + 2 : rows != 2))
                            throw new InvalidOperationException("Unexpected reorder materialization");
                        if (count == 50 && scenario == "move")
                        {
                            // The opt-in path must not change any subsequent regular traversal.
                            int expected = count + 2;
                            if (comparison.ForDisplay(style).EnumeratePairs().Count() != expected ||
                                comparison.ForReview(new StructureStyle()).EnumeratePairs().Count() != expected ||
                                comparison.ForReview(style with { DifferencesOnly = false }).EnumeratePairs().Count() <= expected)
                                throw new InvalidOperationException("Regular or placement-aware projection changed");
                        }
                        var output = new StringBuilder();
                        output.AppendLine($"{display.HiddenChangeCount}|{display.PartiallyVisibleChangeCount}|{display.UnrepresentedChangeCount}");
                        foreach (var entry in display.Changes)
                        {
                            var change = entry.Change;
                            output.AppendLine($"{change.Kind}|{string.Join(",", change.BeforeOrder)}|{string.Join(",", change.AfterOrder)}");
                        }
                        foreach (var order in new[] { StructureComparisonOrder.Before, StructureComparisonOrder.After })
                        {
                            output.AppendLine(order.ToString());
                            foreach (var (left, right) in display.EnumeratePairs(order))
                            {
                                if ((left != null && display.GetCounterpart(left) != right) ||
                                    (right != null && display.GetCounterpart(right) != left))
                                    throw new InvalidOperationException("Invalid pairing");
                                var node = (left ?? right)!;
                                if (node.Kind != StructureNodeKind.Scalar && node.DirectChange is null) continue;
                                output.AppendLine($"{left?.DisplayPath}|{left?.Text}|{right?.DisplayPath}|{right?.Text}");
                            }
                        }
                        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(output.ToString()));
                        Console.WriteLine($"HASH {count} {scenario} {changes} {Convert.ToHexString(hash)}");
                    }

                    void Record(int stage)
                    {
                        var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                        long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                        if (i >= 0) samples[stage].Add((elapsed, allocated));
                        start = Stopwatch.GetTimestamp();
                        bytes = GC.GetAllocatedBytesForCurrentThread();
                    }
                }
                foreach (var (name, data) in new[] { "compare", "display", "pairs" }.Zip(samples))
                    Console.WriteLine($"BENCH {count} {scenario} {name} {data.Select(x => x.Time).Order().ElementAt(5):F1} {data.Select(x => x.Bytes).Order().ElementAt(5)}");
            }
        }
    }
}

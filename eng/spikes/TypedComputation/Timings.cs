using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using Immutive.StructuralView;

internal static class Timings
{
    // Count work separately. The timed mode uses the same source getters with counting disabled.
    private static int reads;
    private static bool count;
    private sealed record Box(int Id, double W, double H)
    {
        internal double Width { get { if (count) reads++; return W; } }
        internal double Height { get { if (count) reads++; return H; } }
    }
    private sealed record Batch(Box[] Boxes);
    private sealed class Cached(Box input)
    {
        internal readonly Lazy<double> Width = new(() => input.Width);
        internal readonly Lazy<double> Height = new(() => input.Height);
    }

    internal static void Run(bool measure)
    {
        var source = StructureSchema.Define<Box>("box", b =>
        {
            b.Scalar("Width", box => box.Width);
            b.Scalar("Height", box => box.Height);
        });
        var width = source.GetField<double>("Width");
        var height = source.GetField<double>("Height");
        var inputs = source.Select(width, height);
        var fixedCode = source.Extend(b =>
        {
            b.Scalar("Diagonal", x => Diagonal(x.Width, x.Height));
            b.Scalar("Area", x => x.Width * x.Height);
        });
        var nested = source.Extend(b =>
        {
            b.Scalar("Diagonal", x => FromTree(inputs.Read(x), Diagonal));
            b.Scalar("Area", x => FromTree(inputs.Read(x), static (w, h) => w * h));
        });
        var shared = source.WithCalculation("Diagonal", new(calculationId: "diag"), v => Diagonal(v[0], v[1]), width, height)
            .WithCalculation("Area", new(calculationId: "area"), v => v[0] * v[1], width, height);
        var mapped = StructureSchema.Define<Cached>("box", b =>
        {
            b.Scalar("Width", x => x.Width.Value);
            b.Scalar("Height", x => x.Height.Value);
            b.Scalar("Diagonal", x => Diagonal(x.Width.Value, x.Height.Value));
            b.Scalar("Area", x => x.Width.Value * x.Height.Value);
        }).MapSource<Box>(x => new(x));

        var box = new Box(7, 3, 4);
        var before = new Batch(Enumerable.Range(1, 512).Select(i => new Box(i, 3, 4)).ToArray());
        var after = new Batch(before.Boxes.Select(b => b.Id % 64 == 0 ? new Box(b.Id, 6, 8) : b).ToArray());
        Trial Single(string mode, StructureSchema<Box> schema, int expected)
        {
            var selected = schema.Select(schema.GetField<double>("Width"),
                schema.GetField<double>("Diagonal"), schema.GetField<double>("Area"));
            return new(mode, () => selected.Read(box).Values.Sum(v => (double)v.Value!), expected);
        }
        Trial Many(string mode, StructureSchema<Box> element, int expected)
        {
            StructureRepeat<Batch, Box> rows = null!;
            var batch = StructureSchema.Define<Batch>("batch", b =>
                rows = b.Repeat("Boxes", x => x.Boxes, x => x.Id, element));
            var all = rows.All();
            var selected = batch.Select(all.Get(width), all.Get(element.GetField<double>("Diagonal")),
                all.Get(element.GetField<double>("Area")));
            return new(mode, () => selected.Compare(before, after).Changes.Count(), expected * 1024);
        }
        if (measure)
        {
            Console.WriteLine($"{RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}, " +
                $"runtime={Environment.Version}, cpus={Environment.ProcessorCount}, server_gc={GCSettings.IsServerGC}");
            Console.WriteLine("operation\tmode\tgetters\titerations\tmedian_us\tmin_us\tmax_us\tB/op");
        }
        RunCases("Read", 20, measure ? 4096 : 0,
            Single("fixed", fixedCode, 5), Single("nested", nested, 5),
            Single("mapped", mapped, 2), Single("shared", shared, 2));
        RunCases("Compare512", 24, measure ? 4 : 0,
            Many("fixed", fixedCode, 5), Many("nested", nested, 5), Many("shared", shared, 2));
    }

    private static double Diagonal(double w, double h) => Math.Sqrt(w * w + h * h);

    private static double FromTree(StructureTree tree, Func<double, double, double> operation)
    {
        using var values = tree.Values.GetEnumerator();
        values.MoveNext();
        double width = (double)values.Current.Value!;
        values.MoveNext();
        return operation(width, (double)values.Current.Value!);
    }

    private const int Samples = 13;
    private sealed record Trial(string Mode, Func<double> Operation, int ExpectedReads)
    {
        public readonly double[] Times = new double[Samples];
        public readonly long[] Allocations = new long[Samples];
    }

    private static void RunCases(string operation, double expected, int iterations, params Trial[] trials)
    {
        count = true;
        foreach (var trial in trials)
        {
            reads = 0;
            double result = trial.Operation();
            if (result != expected || reads != trial.ExpectedReads)
                throw new InvalidOperationException($"{operation}/{trial.Mode}: {result} result, {reads} getters");
        }
        count = false;
        if (iterations == 0) return;
        for (int round = -3; round < Samples; round++)
        {
            for (int i = 0; i < trials.Length; i++)
            {
                var t = trials[(i + round + trials.Length) % trials.Length];
                double sum = 0;
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int j = 0; j < iterations; j++) sum += t.Operation();
                long elapsed = Stopwatch.GetTimestamp() - start;
                bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                if (sum != expected * iterations) throw new InvalidOperationException("Unexpected sum");
                if (round < 0) continue;
                t.Times[round] = elapsed * 1e6 / Stopwatch.Frequency / iterations;
                t.Allocations[round] = bytes / iterations;
            }
        }
        foreach (var t in trials)
        {
            Array.Sort(t.Times);
            Array.Sort(t.Allocations);
            Console.WriteLine($"{operation}\t{t.Mode}\t{t.ExpectedReads}\t{iterations}\t{t.Times[Samples / 2]:F3}" +
                $"\t{t.Times[0]:F3}\t{t.Times[^1]:F3}\t{t.Allocations[Samples / 2]}");
        }
    }
}

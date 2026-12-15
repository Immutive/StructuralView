using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Immutive.StructuralView;
using static Program;
using static ParcelReport;

static class Timings
{
    private sealed class CachedParcel(Parcel input)
    {
        private readonly Lazy<double> width = new(() => input.Width);
        private readonly Lazy<double> height = new(() => input.Height);
        internal double Width => width.Value;
        internal double Height => height.Value;
    }

    private sealed record Batch(Parcel[] Parcels);

    private static StructureSchema<T> AddFormulas<T>(StructureSchema<T> source, Evaluation mode = Evaluation.SeparateRead)
    {
        static FormulaScope<T, double> Inputs(StructureSchema<T> schema)
            => new(schema, new("width", ["width"]), new("height", ["height"]));
        var diagonal = Inputs(source).Bind(Diagonal, Distance, mode: mode);
        var area = Inputs(diagonal.Schema).Bind("width * height", new("area/v1", "area", "cm2"), mode: mode);
        return area.Schema;
    }

    private static StructureSchema<Parcel> Choose(StructureSchema<Parcel> source, params string[] ids)
        => source.Select(ids.Select(id => source.GetField<double>(id)).ToArray());

    private static StructureSchema<Batch> Repeat(StructureSchema<Parcel> source, bool multiple = false)
    {
        var batch = StructureSchema.Define<Batch>("batch", b => b.Repeat("parcels", x => x.Parcels, source));
        var all = batch.GetRepeat<Parcel>("parcels").All();
        var diagonal = all.Get(source.GetField<double>("diagonal"));
        return multiple
            ? batch.Select(all.Get(source.GetField<double>("width")), diagonal, all.Get(source.GetField<double>("area")))
            : batch.Select(diagonal);
    }

    internal static void Verify(bool measure)
    {
        var formula = AddFormulas(Parcel.StructureSchema);
        var slots = AddFormulas(Parcel.StructureSchema, Evaluation.Shared);
        var cached = AddFormulas(StructureSchema.Define<CachedParcel>("parcels", b =>
        {
            b.Scalar("width", x => x.Width);
            b.Scalar("height", x => x.Height);
        })).MapSource<Parcel>(p => new CachedParcel(p));
        var direct = Choose(formula, "width", "diagonal", "area");
        var shared = Choose(cached, "width", "diagonal", "area");
        var sharedSlots = Choose(slots, "width", "diagonal", "area");
        var a = new Parcel(3, 4);
        var b = new Parcel(3, 4);
        var left = direct.Read(a);
        var right = shared.Read(b);
        Check(a.WidthReads + a.HeightReads + b.WidthReads + b.HeightReads == 0);
        Check(Sum(left) == 20 && Sum(right) == 20);
        Check(Sum(left) == 20 && Sum(right) == 20);
        Check(a.WidthReads == 3 && a.HeightReads == 2 && b.WidthReads == 1 && b.HeightReads == 1);

        var before = new Parcel(3, 4);
        var after = new Parcel(6, 8);
        var comparison = sharedSlots.Compare(before, after);
        Parallel.For(0, 8, _ =>
        {
            Check(comparison.Changes.Count() == 3);
            Check(Sum(comparison.Before) == 20 && Sum(comparison.After) == 64);
        });
        Check(before.WidthReads == 1 && before.HeightReads == 1 && after.WidthReads == 1 && after.HeightReads == 1);

        foreach (var mode in new[] { Evaluation.SeparateRead, Evaluation.Shared })
        {
            var fail = Scope(Manual()).Bind("width / 0", Distance, mode: mode);
            var bad = new Parcel(3, 4);
            var failed = fail.Selected.Read(bad);
            var error = Reject(Fault.DivideByZero, () => Sum(failed));
            Parallel.For(0, 8, _ => Check(ReferenceEquals(error, Reject(Fault.DivideByZero, () => Sum(failed)))));
            Check(bad.WidthReads == 1 && bad.HeightReads == 0);
        }

        var choices = Enumerable.Range(0, 10000).Select(i => new Choice($"id-{i}", $"項目{i:0000}", $"価格 / 項目{i:0000}")).ToArray();
        var names = new FieldNames(new object(), choices);
        var token = new Reference("項目9375", false, 0, 8);
        Check(names.Resolve(token) == "id-9375");
        Check(names.Complete("項目937").Count() == 10 && names.Complete("項目").Count() == 20);

        var fixedCode = Parcel.StructureSchema.Extend(x => x.Scalar("diagonal", p =>
        {
            var w = p.Width;
            var h = p.Height;
            return Math.Round(Math.Sqrt(Math.Pow(w, 2) + h * h), 2);
        }));
        // 比較用に幅と高さの取り出し方だけを手書きする。動的な式の束縛は含めない。
        var expression = new Expression<double>(Diagonal, field => field.Name switch
        {
            "width" => 0, "height" => 1, _ => throw new FormulaException(Fault.UnknownField, field.Offset)
        });
        var typed = Parcel.StructureSchema.Extend(x =>
            x.Scalar("diagonal", p => expression.Evaluate([p.Width, p.Height])));
        var typedRead = Choose(typed, "diagonal");
        var fixedRead = Choose(fixedCode, "diagonal");
        var formulaRead = Choose(formula, "diagonal");
        var slotsRead = Choose(slots, "diagonal");
        var sharedRead = Choose(cached, "diagonal");
        var batch = new Batch(Enumerable.Range(0, 512).Select(_ => new Parcel(3, 4)).ToArray());
        var fixedBatch = Repeat(fixedCode);
        var typedBatch = Repeat(typed);
        var formulaBatch = Repeat(formula);
        var slotsBatch = Repeat(slots);
        foreach (var schema in new[] { fixedBatch, typedBatch, formulaBatch, slotsBatch })
            Check(Sum(schema.Read(batch)) == 2560);
        Check(batch.Parcels.All(p => p.WidthReads == 4 && p.HeightReads == 4));
        var separate = Repeat(formula, multiple: true);
        var together = Repeat(slots, multiple: true);
        var sparse = Changed(8);
        var dense = Changed(512);
        CheckBatch(sparse, 8);
        CheckBatch(dense, 512);
        Console.WriteLine("幅・対角線・面積の取得回数は幅 3、高さ 2。MapSource と Lazy、または評価の共有で各 1。");

        static Batch Changed(int changes)
            => new(Enumerable.Range(0, 512).Select(i =>
                i % (512 / changes) == 0 ? new Parcel(6, 8) : new Parcel(3, 4)).ToArray());

        void CheckBatch(Batch after, int changes)
        {
            foreach (var schema in new[] { separate, together })
            {
                var original = new Batch(Enumerable.Range(0, 512).Select(_ => new Parcel(3, 4)).ToArray());
                var count = after.Parcels.Sum(p => p.WidthReads + p.HeightReads);
                var result = schema.Compare(original, after);
                Check(result.Changes.Count() == 3 * changes);
                Check(Sum(result.After) == 20 * 512 + 44 * changes);
                int width = schema == separate ? 3 : 1, height = schema == separate ? 2 : 1;
                Check(original.Parcels.All(p => p.WidthReads == width && p.HeightReads == height));
                Check(after.Parcels.Sum(p => p.WidthReads + p.HeightReads) - count == 512 * (width + height));
            }
        }

        if (!measure) return;
        Console.WriteLine($"{RuntimeInformation.FrameworkDescription} / {RuntimeInformation.OSDescription} / {RuntimeInformation.ProcessArchitecture}");
        Console.WriteLine("処理\t回数/標本\t中央値 ns/回\t割当 B/回");
        var input = new Parcel(3, 4);
        var scope = Scope(Manual());
        Measure("表示名で完全一致", 100000, 1, () => names.Resolve(token) == "id-9375" ? 1 : 0);
        Measure("前方一致10件", 10000, 10, () => names.Complete("項目937").Count());
        Measure("式の解析と定義の構築", 100, 1, () => scope.Bind(Diagonal, Distance).Selected.IsSelected ? 1 : 0);
        Measure("式の解析と定義の構築（評価共有）", 100, 1,
            () => scope.Bind(Diagonal, Distance, mode: Evaluation.Shared).Selected.IsSelected ? 1 : 0);
        Measure("演算列のみ", 100000, 5, () => expression.Evaluate([3, 4]));
        Measure("対角線 C#", 10000, 5, () => Sum(fixedRead.Read(input)));
        Measure("対角線 式の入力を直読", 10000, 5, () => Sum(typedRead.Read(input)));
        Measure("対角線 式", 10000, 5, () => Sum(formulaRead.Read(input)));
        Measure("対角線 式と共有", 10000, 5, () => Sum(sharedRead.Read(input)));
        Measure("対角線 式と評価共有", 10000, 5, () => Sum(slotsRead.Read(input)));
        Measure("幅・対角線・面積", 5000, 20, () => Sum(direct.Read(input)));
        Measure("幅・対角線・面積と共有", 5000, 20, () => Sum(shared.Read(input)));
        Measure("幅・対角線・面積と評価共有", 5000, 20, () => Sum(sharedSlots.Read(input)));
        Measure("512件の対角線 C#", 10, 2560, () => Sum(fixedBatch.Read(batch)));
        Measure("512件の対角線 式の入力を直読", 10, 2560, () => Sum(typedBatch.Read(batch)));
        Measure("512件の対角線 式", 10, 2560, () => Sum(formulaBatch.Read(batch)));
        Measure("512件の対角線 式と評価共有", 10, 2560, () => Sum(slotsBatch.Read(batch)));
        Measure("8件変更 再取得", 4, 24, () => separate.Compare(batch, sparse).Changes.Count());
        Measure("8件変更 評価共有", 4, 24, () => together.Compare(batch, sparse).Changes.Count());
        Measure("512件変更 再取得", 4, 1536, () => separate.Compare(batch, dense).Changes.Count());
        Measure("512件変更 評価共有", 4, 1536, () => together.Compare(batch, dense).Changes.Count());
    }

    private static double Sum(StructureTree tree)
    {
        double result = 0;
        foreach (var item in tree.Values) result += (double)item.Value!;
        return result;
    }

    private static void Measure(string name, int count, double expected, Func<double> run)
    {
        double[] times = new double[9], bytes = new double[9];
        for (int sample = -3; sample < times.Length; sample++)
        {
            double result = 0;
            var start = GC.GetAllocatedBytesForCurrentThread();
            var time = Stopwatch.GetTimestamp();
            for (int i = 0; i < count; i++) result += run();
            var elapsed = Stopwatch.GetElapsedTime(time);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(result == expected * count);
            if (sample < 0) continue;
            times[sample] = elapsed.TotalNanoseconds / count;
            bytes[sample] = (double)allocated / count;
        }
        Array.Sort(times);
        Array.Sort(bytes);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}\t{count}\t{times[4]:F1}\t{bytes[4]:F0}"));
    }
}

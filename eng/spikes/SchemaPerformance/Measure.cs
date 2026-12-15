using System.Diagnostics;

internal sealed class Measure(string name, Func<int> run)
{
    private const int Samples = 13;
    private readonly string label = name;
    private readonly Func<int> operation = run;
    private readonly double[] times = new double[Samples];
    private readonly long[] bytes = new long[Samples];
    private int iterations = 8;
    private int gen2;
    private string counts = "";
    private static int sink;

    // 定義と入力を保持して呼び出す。文字列の整形と検算は測定から外す。
    private double Run(int sample)
    {
        int sum = 0;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < iterations; i++) sum += operation();
        long elapsed = Stopwatch.GetTimestamp() - start;
        Volatile.Write(ref sink, sum);
        bytes[sample] = (GC.GetAllocatedBytesForCurrentThread() - allocated) / iterations;
        double us = elapsed * 1_000_000d / Stopwatch.Frequency;
        times[sample] = us / iterations;
        return us;
    }

    internal static void Group(Calls calls, string changed, string method, params Measure[] cases)
    {
        foreach (var item in cases)
        {
            calls.Reset();
            item.operation();
            item.counts = calls.ToString();
            for (int i = 0; i < 3; i++) item.operation();
            while (item.iterations < 16_384 && item.Run(0) < 8000) item.iterations *= 2;
        }

        // 6 条件なら 0,1,5,2,4,3 の順で始め、次の標本では各番号を 1 ずつ進める。
        // 6 標本ごとにすべての順番と直前の条件を一巡させる。2 条件でも同様。
        for (int round = 0; round < Samples; round++)
        {
            for (int i = 0; i < cases.Length; i++)
            {
                int offset = i % 2 == 0 ? -i / 2 : (i + 1) / 2;
                var item = cases[(round + offset + cases.Length) % cases.Length];
                int before = GC.CollectionCount(2);
                item.Run(round);
                item.gen2 += GC.CollectionCount(2) - before;
            }
        }
        foreach (var item in cases)
        {
            Array.Sort(item.times);
            Array.Sort(item.bytes);
            const int middle = Samples / 2;
            double us = item.times[middle];
            long allocated = item.bytes[middle];
            Console.WriteLine($"{changed}\t{method}\t{item.label}\t{item.iterations}\t{us:F3}\t{item.times[0]:F3}\t{item.times[^1]:F3}" +
                $"\t{us / cases[0].times[middle]:F4}\t{allocated}\t{(double)allocated / cases[0].bytes[middle]:F4}\t{item.counts}\t{item.gen2}");
        }
    }
}

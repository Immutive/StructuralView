using System.Diagnostics;

internal sealed class Measure(string name, Func<int> run)
{
    private const int Samples = 9;
    private readonly string label = name;
    private readonly Func<int> operation = run;
    private readonly double[] times = new double[Samples];
    private readonly long[] bytes = new long[Samples];
    private int iterations = 1;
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

    internal static void Group(bool checkOnly, Calls calls, string changed, string method, params Measure[] cases)
    {
        foreach (var item in cases)
        {
            calls.Reset();
            int result = item.operation();
            item.counts = calls.ToString();
            Console.WriteLine($"# {changed}/{method}/{item.label} result={result}, keys/prices/quantities/costs={item.counts}");
            if (checkOnly) continue;
            for (int i = 0; i < 3; i++) item.operation();
            while (item.iterations < 16_384 && item.Run(0) < 4000) item.iterations *= 2;
        }
        if (checkOnly) return;

        // 各標本で先頭をずらし、同じ実行順による偏りを減らす。
        for (int round = 0; round < Samples; round++)
            for (int i = 0; i < cases.Length; i++) cases[(i + round) % cases.Length].Run(round);
        foreach (var item in cases)
        {
            Array.Sort(item.times);
            Array.Sort(item.bytes);
            const int middle = Samples / 2;
            double us = item.times[middle];
            long allocated = item.bytes[middle];
            Console.WriteLine($"{changed}\t{method}\t{item.label}\t{item.iterations}\t{us:F3}\t{item.times[0]:F3}\t{item.times[^1]:F3}" +
                $"\t{us / cases[0].times[middle]:F4}\t{allocated}\t{(double)allocated / cases[0].bytes[middle]:F4}\t{item.counts}");
        }
    }
}

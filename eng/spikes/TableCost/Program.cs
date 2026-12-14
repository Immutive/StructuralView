using System.Globalization;
using System.Text;
using Immutive.StructuralView;

var ja = CultureInfo.GetCultureInfo("ja-JP");
var style = new StructureStyle { UICulture = ja, Culture = ja, DifferencesOnly = false };
var line = StructureSchema.Define<Line>("line", b =>
{
    b.Scalar("Amount", x => x.Amount);
    b.Scalar("Count", x => x.Count);
});
var order = StructureSchema.Define<Order>("order",
    b => b.Repeat("Lines", x => x.Lines, x => x.Id, line, StringComparer.OrdinalIgnoreCase, "line-id"));

Console.WriteLine(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
Reuse.Check();
foreach (int size in new[] { 64, 256 }) MeasureSparse(size);
foreach (int size in new[] { 1000, 10000 }) MeasureLiveBytes(size);

void MeasureSparse(int size)
{
    var item = StructureSchema.Define<Line>("item", b =>
    {
        for (int j = 0; j < size; j++)
        {
            int column = j;
            b.Scalar("P" + column, x => x.Count == column ? x.Amount : 0);
        }
    });
    var schema = StructureSchema.Define<Order>("sparse", b => b.Repeat("Lines", x => x.Lines, x => x.Id, item));
    Order Make(int amount) => new(Enumerable.Range(0, size).Select(i => new Line(i.ToString(), amount, i)).ToArray());
    var comparison = schema.Compare(Make(0), Make(1));
    if (comparison.Changes.Count() != size) throw new InvalidOperationException("Unexpected change count.");
    foreach (var shape in Enum.GetValues<StructureTableShape>())
    {
        var text = comparison.RenderMarkdown(style with { DifferencesOnly = true, Layout = new StructureLayout.Flat(shape) });
        Console.WriteLine($"sparse {size}×{size} {shape} utf8={Encoding.UTF8.GetByteCount(text)}");
    }
}

void MeasureLiveBytes(int size)
{
    var data = Enumerable.Range(0, size).Select(i => new Line(i.ToString(), i * 2, i * 3)).ToArray();
    var tree = order.Read(new(data));
    var comparison = order.Compare(new(data), new(data));
    if (tree.Values.Count() != 2 * size || comparison.Changes.Any())
        throw new InvalidOperationException("Unexpected input.");
    foreach (var shape in Enum.GetValues<StructureTableShape>())
    {
        var layout = style with { Layout = new StructureLayout.Flat(shape) };
        Check("tree", writer => tree.WriteMarkdown(writer, layout));
        Check("comparison", writer => comparison.WriteMarkdown(writer, layout));

        void Check(string source, Action<TextWriter> render)
        {
            render(TextWriter.Null);
            using var writer = new SamplingWriter();
            var baseline = GC.GetTotalMemory(true);
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            render(writer);
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            var retained = GC.GetTotalMemory(true) - baseline;
            Console.WriteLine($"{size} {shape} {source} allocated={allocated} first={writer.Live - baseline} retained={retained}");
            GC.KeepAlive(render);
        }
    }
}

sealed record Line(string Id, int Amount, int Count);
sealed record Order(IReadOnlyList<Line> Lines);
sealed class SamplingWriter : TextWriter
{
    public override Encoding Encoding => Encoding.UTF8;
    internal long Live { get; private set; }
    public override void WriteLine(string? value)
    {
        if (Live == 0) Live = GC.GetTotalMemory(true);
    }
}

using Immutive.Invariants;
using System.Diagnostics;

var w = Window.Create(10, 20, "A");
Window.Calls = 0;
var both = w.With(Start: 30, End: 40);
Check(Window.Calls == 1 && both.Start == 30 && both.End == 40 && both.Note == "A");
Check(!w.TryWith(out var bad, out var errors, Start: 30) && bad == null &&
    errors.Single().Code == "Ordered" && errors[0].Members.SequenceEqual(["Start","End"]));
Check(Window.Calls == 2 && w.Start == 10 && w.End == 20);
Check(w.With(Note: null).Note == null && w.With(Start: 0).Start == 0);
Check(w.With().Note == "A" && w.With(End: 40, Start: 30).Start == 30);
try { w.With(Start: 20); throw new Exception(); }
catch (InvariantException e) { Check(e.Violations.Single().Code == "Ordered"); }
foreach (var start in new[]{int.MinValue,0,10,20,30,int.MaxValue})
foreach (var end in new[]{int.MinValue,0,10,20,30,int.MaxValue})
{
    var ok = w.TryWith(out var copy, out var failures, Start:start, End:end);
    Check(ok == (start < end) && (ok ? copy!.Start == start && copy.End == end : copy == null && failures.Count == 1));
}
Console.WriteLine($"PASS {Environment.Version} boundaries=36");
Func<int,Window> direct = i => Window.Create(i, w.End, w.Note);
Func<int,Window> update = i => w.With(Start:i);
foreach(var f in new[]{direct,update}) Measure(f);
for(int j=0;j<7;j++)
{
    var a = Measure(j%2==0?direct:update);
    var b = Measure(j%2==0?update:direct);
    Console.WriteLine($"PAIR direct={(j%2==0?a:b)} update={(j%2==0?b:a)}");
}
static (long us,long bytes) Measure(Func<int,Window> f)
{
    var bytes=GC.GetAllocatedBytesForCurrentThread();
    var start=Stopwatch.GetTimestamp();
    int sum=0;
    for(int i=0;i<100000;i++) sum+=f(i%10).Start;
    var us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
    Check(sum==450000);
    return (us,GC.GetAllocatedBytesForCurrentThread()-bytes);
}
static void Check(bool ok) { if(!ok) throw new Exception("contract"); }

public readonly struct Update<T>(T value)
{
    private readonly bool supplied=true;
    public T Or(T original) => supplied ? value : original;
    public static implicit operator Update<T>(T value) => new(value);
}

[GenerateInvariantFactory, GenerateUpdates]
public sealed partial class Window
{
    public int Start { get; }
    public int End { get; }
    public string? Note { get; }
    public static int Calls;
    [Invariant(nameof(Start),nameof(End))]
    private static bool Ordered(int start,int end) { Calls++; return start < end; }

}

internal sealed class GenerateUpdatesAttribute : Attribute { }
[GenerateInvariantFactory]
public sealed partial class Base3
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}
[GenerateInvariantFactory, GenerateUpdates]
public sealed partial class Plus3
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}
[GenerateInvariantFactory]
public sealed partial class Base10
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    public int P3 { get; }
    public int P4 { get; }
    public int P5 { get; }
    public int P6 { get; }
    public int P7 { get; }
    public int P8 { get; }
    public int P9 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}
[GenerateInvariantFactory, GenerateUpdates]
public sealed partial class Plus10
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    public int P3 { get; }
    public int P4 { get; }
    public int P5 { get; }
    public int P6 { get; }
    public int P7 { get; }
    public int P8 { get; }
    public int P9 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}
[GenerateInvariantFactory]
public sealed partial class Base50
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    public int P3 { get; }
    public int P4 { get; }
    public int P5 { get; }
    public int P6 { get; }
    public int P7 { get; }
    public int P8 { get; }
    public int P9 { get; }
    public int P10 { get; }
    public int P11 { get; }
    public int P12 { get; }
    public int P13 { get; }
    public int P14 { get; }
    public int P15 { get; }
    public int P16 { get; }
    public int P17 { get; }
    public int P18 { get; }
    public int P19 { get; }
    public int P20 { get; }
    public int P21 { get; }
    public int P22 { get; }
    public int P23 { get; }
    public int P24 { get; }
    public int P25 { get; }
    public int P26 { get; }
    public int P27 { get; }
    public int P28 { get; }
    public int P29 { get; }
    public int P30 { get; }
    public int P31 { get; }
    public int P32 { get; }
    public int P33 { get; }
    public int P34 { get; }
    public int P35 { get; }
    public int P36 { get; }
    public int P37 { get; }
    public int P38 { get; }
    public int P39 { get; }
    public int P40 { get; }
    public int P41 { get; }
    public int P42 { get; }
    public int P43 { get; }
    public int P44 { get; }
    public int P45 { get; }
    public int P46 { get; }
    public int P47 { get; }
    public int P48 { get; }
    public int P49 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}
[GenerateInvariantFactory, GenerateUpdates]
public sealed partial class Plus50
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    public int P3 { get; }
    public int P4 { get; }
    public int P5 { get; }
    public int P6 { get; }
    public int P7 { get; }
    public int P8 { get; }
    public int P9 { get; }
    public int P10 { get; }
    public int P11 { get; }
    public int P12 { get; }
    public int P13 { get; }
    public int P14 { get; }
    public int P15 { get; }
    public int P16 { get; }
    public int P17 { get; }
    public int P18 { get; }
    public int P19 { get; }
    public int P20 { get; }
    public int P21 { get; }
    public int P22 { get; }
    public int P23 { get; }
    public int P24 { get; }
    public int P25 { get; }
    public int P26 { get; }
    public int P27 { get; }
    public int P28 { get; }
    public int P29 { get; }
    public int P30 { get; }
    public int P31 { get; }
    public int P32 { get; }
    public int P33 { get; }
    public int P34 { get; }
    public int P35 { get; }
    public int P36 { get; }
    public int P37 { get; }
    public int P38 { get; }
    public int P39 { get; }
    public int P40 { get; }
    public int P41 { get; }
    public int P42 { get; }
    public int P43 { get; }
    public int P44 { get; }
    public int P45 { get; }
    public int P46 { get; }
    public int P47 { get; }
    public int P48 { get; }
    public int P49 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}
[GenerateInvariantFactory]
public sealed partial class Base100
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    public int P3 { get; }
    public int P4 { get; }
    public int P5 { get; }
    public int P6 { get; }
    public int P7 { get; }
    public int P8 { get; }
    public int P9 { get; }
    public int P10 { get; }
    public int P11 { get; }
    public int P12 { get; }
    public int P13 { get; }
    public int P14 { get; }
    public int P15 { get; }
    public int P16 { get; }
    public int P17 { get; }
    public int P18 { get; }
    public int P19 { get; }
    public int P20 { get; }
    public int P21 { get; }
    public int P22 { get; }
    public int P23 { get; }
    public int P24 { get; }
    public int P25 { get; }
    public int P26 { get; }
    public int P27 { get; }
    public int P28 { get; }
    public int P29 { get; }
    public int P30 { get; }
    public int P31 { get; }
    public int P32 { get; }
    public int P33 { get; }
    public int P34 { get; }
    public int P35 { get; }
    public int P36 { get; }
    public int P37 { get; }
    public int P38 { get; }
    public int P39 { get; }
    public int P40 { get; }
    public int P41 { get; }
    public int P42 { get; }
    public int P43 { get; }
    public int P44 { get; }
    public int P45 { get; }
    public int P46 { get; }
    public int P47 { get; }
    public int P48 { get; }
    public int P49 { get; }
    public int P50 { get; }
    public int P51 { get; }
    public int P52 { get; }
    public int P53 { get; }
    public int P54 { get; }
    public int P55 { get; }
    public int P56 { get; }
    public int P57 { get; }
    public int P58 { get; }
    public int P59 { get; }
    public int P60 { get; }
    public int P61 { get; }
    public int P62 { get; }
    public int P63 { get; }
    public int P64 { get; }
    public int P65 { get; }
    public int P66 { get; }
    public int P67 { get; }
    public int P68 { get; }
    public int P69 { get; }
    public int P70 { get; }
    public int P71 { get; }
    public int P72 { get; }
    public int P73 { get; }
    public int P74 { get; }
    public int P75 { get; }
    public int P76 { get; }
    public int P77 { get; }
    public int P78 { get; }
    public int P79 { get; }
    public int P80 { get; }
    public int P81 { get; }
    public int P82 { get; }
    public int P83 { get; }
    public int P84 { get; }
    public int P85 { get; }
    public int P86 { get; }
    public int P87 { get; }
    public int P88 { get; }
    public int P89 { get; }
    public int P90 { get; }
    public int P91 { get; }
    public int P92 { get; }
    public int P93 { get; }
    public int P94 { get; }
    public int P95 { get; }
    public int P96 { get; }
    public int P97 { get; }
    public int P98 { get; }
    public int P99 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}
[GenerateInvariantFactory, GenerateUpdates]
public sealed partial class Plus100
{
    public int P0 { get; }
    public int P1 { get; }
    public int P2 { get; }
    public int P3 { get; }
    public int P4 { get; }
    public int P5 { get; }
    public int P6 { get; }
    public int P7 { get; }
    public int P8 { get; }
    public int P9 { get; }
    public int P10 { get; }
    public int P11 { get; }
    public int P12 { get; }
    public int P13 { get; }
    public int P14 { get; }
    public int P15 { get; }
    public int P16 { get; }
    public int P17 { get; }
    public int P18 { get; }
    public int P19 { get; }
    public int P20 { get; }
    public int P21 { get; }
    public int P22 { get; }
    public int P23 { get; }
    public int P24 { get; }
    public int P25 { get; }
    public int P26 { get; }
    public int P27 { get; }
    public int P28 { get; }
    public int P29 { get; }
    public int P30 { get; }
    public int P31 { get; }
    public int P32 { get; }
    public int P33 { get; }
    public int P34 { get; }
    public int P35 { get; }
    public int P36 { get; }
    public int P37 { get; }
    public int P38 { get; }
    public int P39 { get; }
    public int P40 { get; }
    public int P41 { get; }
    public int P42 { get; }
    public int P43 { get; }
    public int P44 { get; }
    public int P45 { get; }
    public int P46 { get; }
    public int P47 { get; }
    public int P48 { get; }
    public int P49 { get; }
    public int P50 { get; }
    public int P51 { get; }
    public int P52 { get; }
    public int P53 { get; }
    public int P54 { get; }
    public int P55 { get; }
    public int P56 { get; }
    public int P57 { get; }
    public int P58 { get; }
    public int P59 { get; }
    public int P60 { get; }
    public int P61 { get; }
    public int P62 { get; }
    public int P63 { get; }
    public int P64 { get; }
    public int P65 { get; }
    public int P66 { get; }
    public int P67 { get; }
    public int P68 { get; }
    public int P69 { get; }
    public int P70 { get; }
    public int P71 { get; }
    public int P72 { get; }
    public int P73 { get; }
    public int P74 { get; }
    public int P75 { get; }
    public int P76 { get; }
    public int P77 { get; }
    public int P78 { get; }
    public int P79 { get; }
    public int P80 { get; }
    public int P81 { get; }
    public int P82 { get; }
    public int P83 { get; }
    public int P84 { get; }
    public int P85 { get; }
    public int P86 { get; }
    public int P87 { get; }
    public int P88 { get; }
    public int P89 { get; }
    public int P90 { get; }
    public int P91 { get; }
    public int P92 { get; }
    public int P93 { get; }
    public int P94 { get; }
    public int P95 { get; }
    public int P96 { get; }
    public int P97 { get; }
    public int P98 { get; }
    public int P99 { get; }
    [Invariant(nameof(P0))]
    private static bool Valid(int x) => x >= 0;
}

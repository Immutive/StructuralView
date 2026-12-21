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

[GenerateInvariantFactory]
public sealed partial class Window
{
    public int Start { get; }
    public int End { get; }
    public string? Note { get; }
    public static int Calls;
    [Invariant(nameof(Start),nameof(End))]
    private static bool Ordered(int start,int end) { Calls++; return start < end; }

    // Candidate generated surface. Only the existing factory constructs instances.
    public Window With(Update<int> Start=default, Update<int> End=default, Update<string?> Note=default) =>
        Create(Start.Or(this.Start), End.Or(this.End), Note.Or(this.Note));
    public bool TryWith(out Window? result, out IReadOnlyList<Violation> violations,
        Update<int> Start=default, Update<int> End=default, Update<string?> Note=default) =>
        TryCreate(Start.Or(this.Start), End.Or(this.End), Note.Or(this.Note), out result, out violations);
}

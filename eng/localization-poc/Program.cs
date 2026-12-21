using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Immutive.Localization;
using LocalizationProbe;

var ja = CultureInfo.GetCultureInfo("ja");
var jp = CultureInfo.GetCultureInfo("ja-JP");
var en = CultureInfo.GetCultureInfo("en-US");
var de = CultureInfo.GetCultureInfo("de");
var type = typeof(Resources);
var cultures = new[] { ja, jp, en, de, CultureInfo.InvariantCulture };
var keys = new (string? First, string? Second, string? Third)[]
{
    ("Member", "Model", "Common"), ("Missing", "Model", "Common"),
    ("Blank", "Missing", "Common"), ("Unknown", null, null),
    (null, "Model", null), ("Explicit", null, null)
};
var manager = new System.Resources.ResourceManager(type);
string? Standard(CultureInfo culture, (string? First,string? Second,string? Third) key)
{
    for(var c=culture; ;c=c.Parent)
    {
        var set=manager.GetResourceSet(c,true,false);
        string? Find(string? k)
        {
            var value=k==null?null:set?.GetString(k);
            return string.IsNullOrWhiteSpace(value)?null:value;
        }
        var text=Find(key.First)??Find(key.Second)??Find(key.Third);
        if(text!=null || c.Name.Length==0) return text;
    }
}
var previous = CultureInfo.CurrentUICulture;
foreach (var culture in cultures)
foreach (var key in keys)
foreach (var exact in new[] { false, true })
{
    var expected = Baseline(culture, key, exact);
    Require(ResourceResolver.FindTemplate(type, culture, key.First, key.Second, key.Third, exact) == expected, "paired template");
}
Require(ResourceResolver.FindTemplate(type, ja, "Member", "Model", "Common") == "共通", "language before specificity");
Require(ResourceResolver.FindTemplate(type, jp, "Member", "Model", "Common", true) == null, "exact missing");
Require(ResourceResolver.FindTemplate(type, jp, "Member", "Model", "Common") == "共通", "parent fallback");
Require(ResourceResolver.FindTemplate(type, en, "Member", "Model", "Common") == "member", "neutral specificity");
Require(ResourceResolver.GetText(type, "Blank", ja) == " ", "literal whitespace");
Require(ResourceResolver.GetText(type, "Unknown", ja) == null, "missing key");
Require(ResourceResolver.GetText(type, "Label", jp) == "面積", "label fallback");
Require(ResourceResolver.FindTemplate(typeof(OtherResources), ja, "Common") == "other", "separate source");
Parallel.For(0, 60000, index =>
{
    var culture = cultures[index % cultures.Length];
    var key = keys[index % keys.Length];
    var before = CultureInfo.CurrentUICulture;
    Require(ResourceResolver.FindTemplate(type, culture, key.First, key.Second, key.Third) ==
        Baseline(culture, key, false), "parallel equality");
    Require(Equals(before, CultureInfo.CurrentUICulture), "parallel culture");
});
Require(Equals(previous, CultureInfo.CurrentUICulture), "caller culture");
Console.WriteLine("LOC-02: 60 paired cases, 60000 parallel lookups and explicit expectations passed.");
Console.WriteLine($"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; CPU={Environment.ProcessorCount}; tiering={Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")}; commit={Environment.GetEnvironmentVariable("GITHUB_SHA")}");
Console.WriteLine("case\tbaseline_us\tcandidate_us\tbaseline_bytes\tcandidate_bytes\titerations");
foreach (var (name, culture, key) in new[] {
    ("exact-hit", ja, (First: (string?)"Common", Second: (string?)null, Third: (string?)null)),
    ("parent-hit", jp, (First: (string?)"Member", Second: (string?)"Model", Third: (string?)"Common")),
    ("all-missing", jp, (First: (string?)"Missing", Second: (string?)"Unknown", Third: (string?)null))
})
{
    Func<string?> old = () => Baseline(culture, key, false);
    Func<string?> next = () => ResourceResolver.FindTemplate(type, culture, key.First, key.Second, key.Third);
    Func<string?> standard = () => Standard(culture,key);
    Require(old() == next() && standard() == next(), name);
    const int iterations = 100000;
    for (int i = 0; i < iterations; i++) { _ = standard(); _ = old(); _ = next(); }
    var direct = new (double Us,long Bytes)[7];
    var a = new (double Us, long Bytes)[7];
    var b = new (double Us, long Bytes)[7];
    for (int i = 0; i < a.Length; i++)
    {
        if(i%2==0) direct[i]=Measure(standard,iterations);
        if (i % 2 == 0) { a[i] = Measure(old, iterations); b[i] = Measure(next, iterations); }
        else { b[i] = Measure(next, iterations); a[i] = Measure(old, iterations); }
        if(i%2!=0) direct[i]=Measure(standard,iterations);
    }
    Console.WriteLine($"BCL {name} {direct.Select(x=>x.Us).Order().ElementAt(3)} {direct.Select(x=>x.Bytes).Order().ElementAt(3)}");
    Console.WriteLine(FormattableString.Invariant($"{name}\t{a.Select(x => x.Us).Order().ElementAt(3):F2}\t{b.Select(x => x.Us).Order().ElementAt(3):F2}\t{a.Select(x => x.Bytes).Order().ElementAt(3)}\t{b.Select(x => x.Bytes).Order().ElementAt(3)}\t{iterations}"));
}
string? Baseline(CultureInfo culture, (string? First, string? Second, string? Third) key, bool exact)
{
    // Pre-extraction RuleMessage.InLanguage / Read lookup, without formatting.
    for (var current = culture; ; current = current.Parent)
    {
        var resources = BaselineResourceText.For(type).Exact(current);
        string? Find(string? k)
        {
            var text = k == null ? null : BaselineResourceText.GetString(resources, k);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        var result = resources == null ? null : Find(key.First) ?? Find(key.Second) ?? Find(key.Third);
        if (result != null || exact || current.Name.Length == 0) return result;
    }
}
static (double Us, long Bytes) Measure(Func<string?> read, int iterations)
{
    string? result = null;
    var bytes = GC.GetAllocatedBytesForCurrentThread();
    var start = Stopwatch.GetTimestamp();
    for (int i = 0; i < iterations; i++) result = read();
    var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
    var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
    GC.KeepAlive(result);
    return (elapsed, allocated);
}
static void Require(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
}
namespace LocalizationProbe
{
    internal sealed class Resources { }
    internal sealed class OtherResources { }
}

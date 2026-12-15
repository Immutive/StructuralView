using Immutive.StructuralView;
#if OLD
using Builder = Immutive.StructuralView.StructureView;
using Schema = Immutive.StructuralView.StructureView<Order>;
#else
using Builder = Immutive.StructuralView.StructureSchema;
using Schema = Immutive.StructuralView.StructureSchema<Order>;
#endif

const string policy = "line-v1";
const string calculation = "fee-v1";
string[] selections = ["scalar", "index", "key", "all-key", "all-index", "mixed"];
var reads = 0;
var folder = args[1];
string Filename(string name) => Path.Combine(folder, name + ".json");

Schema Build(string? policyId, string calculationId, decimal factor = 1)
{
    decimal Fee(Order o) { reads++; return o.Fee * factor; }
    IReadOnlyList<Line> Rows(Order o) { reads++; return o.Lines; }
    int Key(Line l) { reads++; return l.Id; }
    decimal Price(Line l) { reads++; return l.Price; }
    var line = Builder.Define<Line>("line", b => b.Scalar("Price", Price));
    return Builder.Define<Order>("order", b =>
    {
        b.Scalar("Fee", Fee, contract: new(calculationId: calculationId));
        b.Repeat("Ordered", Rows, line);
        b.Repeat("Keyed", Rows, Key, line, policyId: policyId);
    });
}

var schema = Build(policy, calculation);
if (args[0] == "save")
{
    Directory.CreateDirectory(folder);
#if OLD
    var fee = schema.Field<decimal>("Fee");
    var positional = schema.Repeat<Line>("Ordered");
    var keyed = schema.Repeat<Line>("Keyed");
    var byPosition = positional.Element.Field<decimal>("Price");
    var byCode = keyed.Element.Field<decimal>("Price");
#else
    var fee = schema.GetField<decimal>("Fee");
    var positional = schema.GetRepeat<Line>("Ordered");
    var keyed = schema.GetRepeat<Line>("Keyed");
    var byPosition = positional.Element.GetField<decimal>("Price");
    var byCode = keyed.Element.GetField<decimal>("Price");
#endif
    void Save(string name, Schema selected) => File.WriteAllText(Filename(name), selected.SaveSelection());
    File.WriteAllText(Filename("definition"), schema.ExportStructure(t => t.Name).ToJson());
    Save("scalar", schema.Select(fee));
    Save("index", schema.Select(positional.ByIndex(0).Get(byPosition)));
    Save("key", schema.Select(keyed.ByKey(7).Get(byCode)));
    Save("all-key", schema.Select(keyed.All().Get(byCode)));
    Save("all-index", schema.Select(positional.All().Get(byPosition)));
    Save("mixed", schema.Select(fee, keyed.ByKey(7).Get(byCode)));
    Check(reads == 0, "保存時の入力取得");
    return;
}

bool format1 = folder.StartsWith("0.1.0-", StringComparison.Ordinal);
string saved = File.ReadAllText(Filename("definition"));
#if OLD
if (!format1)
{
    Reject(() => StructureDefinitionSnapshot.FromJson(saved));
    foreach (var name in selections)
        Reject(() => schema.RestoreSelection(File.ReadAllText(Filename(name))));
    Check(reads == 0, "形式 2 の拒否前に入力を取得");
    Console.WriteLine("形式 2 の定義と選択 6 種を拒否");
    return;
}

static void Reject(Action restore)
{
    try { restore(); }
    catch (ArgumentException) { return; }
    throw new InvalidOperationException("未対応の形式を受理");
}
#endif
var previous = StructureDefinitionSnapshot.FromJson(saved);
Check(previous.Version == (format1 ? 1 : 2), "定義の形式");
var unchanged = schema.ExportStructure(t => t.Name);
// 形式 1 の保存時には指定した照合規則 ID が記録されなかった。
bool upgrade = format1 && unchanged.Version == 2;
foreach (var (scenario, current, keyDelta, feeDelta) in new[]
{
    ("同じ設定", schema, upgrade, false),
    ("照合 ID なし", Build(null, calculation), !format1, false),
    ("照合 ID 変更", Build("line-v2", calculation), unchanged.Version == 2, false),
    ("計算 ID 変更", Build(policy, "fee-v2"), upgrade, true),
    ("実装だけ変更", Build(policy, calculation, 2), upgrade, false)
})
{
    Check(reads == 0, "定義の構築時の取得");
    var diffs = previous.Compare(current.ExportStructure(t => t.Name));
    Check(diffs.Count == (keyDelta ? 1 : 0) + (feeDelta ? 1 : 0), scenario);
    Check(!keyDelta || diffs.Any(d => d.FieldId == "auto:m:Keyed"), "照合規則の差分");
    Check(!feeDelta || diffs.Any(d => d.Before?.CalculationId == calculation &&
        d.After?.CalculationId == "fee-v2"), "計算規則の差分");

    // 比較との差を調べるため、定義が変わった場合も選択だけの復元可否を検査する。
    var restored = new Dictionary<string, Schema>();
    foreach (var name in selections)
    {
        bool keyed = name is "key" or "all-key" or "mixed";
        bool reject = (upgrade && name == "all-index") || ((keyDelta || upgrade) && keyed);
        string json = File.ReadAllText(Filename(name));
        try { restored[name] = current.RestoreSelection(json); }
        catch (ArgumentException) when (reject) { continue; }
        Check(!reject, "拒否されるべき選択 " + name);
    }
    Check(reads == 0, "復元時の入力取得");
    Console.WriteLine($"{scenario}　定義差分 {diffs.Count} 件、選択の復元 {restored.Count} 件");
    if (diffs.Count != 0) continue;

    var input = new Order(400m, [new(8, 60m), new(7, 90m)]);
    var later = new Order(700m, [new(7, 80m), new(8, 55m)]);
    decimal fee = scenario == "実装だけ変更" ? 800m : 400m;
    Check(restored["scalar"].Read(input).Values.Single().Value is decimal actual && actual == fee, "送料");
    Check(restored["index"].Read(input).Values.Single().Value is 60m, "先頭の価格");
    if (restored.TryGetValue("key", out var key))
    {
        var change = key.Compare(input, later).Changes.Single();
        Check(change.Before?.Value is 90m && change.After?.Value is 80m, "明細 7 の価格");
        Check(restored["mixed"].Read(input).Values.Select(v => v.Value).SequenceEqual([fee, 90m]), "一括");
        foreach (var name in new[] { "all-key", "all-index" })
            Check(restored[name].Read(input).Values.Select(v => v.Value).SequenceEqual([60m, 90m]), name);
    }
    reads = 0;
}

static void Check(bool test, string message)
{
    if (!test) throw new InvalidOperationException(message);
}

record Order(decimal Fee, IReadOnlyList<Line> Lines);
record Line(int Id, decimal Price);

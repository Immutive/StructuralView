using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Immutive.StructuralView;

if (args is ["restore"])
{
    var fromInput = SavedReport.Restore(Console.In.ReadToEnd());
    Check(Order.Reads == 0);
    CheckAmounts(fromInput);
    Console.WriteLine("Line 7 tax = 10. One change = 10 -> 15");
    return;
}

var report = new OrderReport(1, "line-v1", [new("tax-v1", 10)]);
var full = report.Build();
var lines = full.Repeat<Line>(nameof(Order.Lines));
var selected = full.Select(lines.ByKey(7).Get(lines.Element.Field<decimal>("Tax")));
var saved = SavedReport.Save(report, selected);
var json = saved.ToJson();
if (args is ["save"])
{
    Console.Write(json);
    return;
}

// 既存の選択だけで復元できるのは、計算項目を含むスキーマが既にある場合。
var baseSchema = (report with { Additions = [] }).Build();
var selection = selected.SaveSelection();
var definition = StructureDefinitionSnapshot.FromJson(saved.Definition.GetRawText());
Check(definition.Compare(SavedReport.Snapshot(baseSchema)).Any(d => d.Kind == StructureDefinitionChangeKind.Removed));
Reject<ArgumentException>(() => baseSchema.RestoreSelection(selection));
var restored = SavedReport.Restore(json);
Check(restored.SaveSelection() == selection);

// 新しい設定と古い契約が混在した場合も、入力を渡す前に拒否する。
void RejectReport(OrderReport changed) =>
    Reject<InvalidDataException>(() => SavedReport.Restore((saved with { Report = changed }).ToJson()));

RejectReport(report with { Version = 2 });
RejectReport(report with { Match = "unknown" });
RejectReport(report with { Match = "product-v1" });
RejectReport(report with { Additions = [new("unknown", 10)] });
RejectReport(report with { Additions = [new("tax-v1", -1)] });
RejectReport(report with { Additions = [new("tax-v1", 10), new("tax-v1", 8)] });
RejectReport(report with { Additions = [new("tax-v1", 8)] });
Reject<JsonException>(() => SavedReport.Restore(json.Insert(1, "\"Getter\":\"custom\",")));
Reject<JsonException>(() => SavedReport.Restore(json.Insert(1, "\"Type\":\"Unknown.Order\",")));
Reject<JsonException>(() => SavedReport.Restore(json.Replace("\"Version\":1", "\"Version\":1,\"Version\":1", StringComparison.Ordinal)));
var duplicate = saved with { Selection = JsonElement.Parse(selection.Insert(1, "\"x\":0,\"x\":0,")) };
Reject<JsonException>(() => SavedReport.Restore(duplicate.ToJson()));
foreach (var name in new[] { "Definition", "Selection" })
{
    var unknownVersion = JsonNode.Parse(json)!;
    unknownVersion[name]!["version"] = 999;
    Reject<ArgumentException>(() => SavedReport.Restore(unknownVersion.ToJsonString()));
}
var product = (report with { Match = "product-v1" }).Build();
Reject<ArgumentException>(() => product.RestoreSelection(selection));

// 同じ項目の格納型が int だった以前の定義を再現する。
var baseLines = baseSchema.Repeat<Line>(nameof(Order.Lines));
var contract = new StructureFieldContract(unitId: "JPY", calculationId: "tax-v1/10");
var previous = baseSchema.Extend(baseLines, "pricing", b =>
    b.Scalar("Tax", line => (int)(line.Amount / 10m), contract: contract));
var oldDefinition = SavedReport.Snapshot(previous);
Check(previous.RestoreSelection(selection).SaveSelection() == selection);
var typeChange = oldDefinition.Compare(definition).Single();
Check(typeChange.Before?.ValueTypeId == "int32" && typeChange.After?.ValueTypeId == "decimal");
var old = saved with { Definition = JsonElement.Parse(oldDefinition.ToJson()) };
Reject<InvalidDataException>(() => SavedReport.Restore(old.ToJson()));
Check(Order.Reads == 0);
Console.WriteLine("Validation passed. Order reads before execution = 0");

CheckAmounts(selected);
CheckAmounts(report.Build().RestoreSelection(selection));
CheckAmounts(restored);
Console.WriteLine("Line 7 tax = 10. One change = 10 -> 15");

static Order Before() => new(new(7, 31, 100m), new(8, 32, 600m));

static void CheckAmounts(StructureSchema<Order> schema)
{
    var before = Before();
    var after = new Order(new(8, 32, 800m), new(7, 31, 150m));
    Check(schema.Read(before).Values.Single().Value is 10m);
    var change = schema.Compare(before, after).Changes.Single();
    Check(change.Kind == StructureChangeKind.Modified && change.Path[^1].MemberId == "Tax" &&
        change.Before?.Value is 10m && change.After?.Value is 15m);
    Check(Order.Reads > 0);
}

// 誤って同じ計算 ID を使い回した場合、定義の比較だけでは式の誤りを検出できない。
var buggy = baseSchema.Extend(baseLines, "pricing", b =>
    b.Scalar("Tax", line => line.Amount / 5m, contract: contract));
Check(definition.Compare(SavedReport.Snapshot(buggy)).Count == 0);
Check(buggy.RestoreSelection(selection).Read(Before()).Values.Single().Value is 20m);
Console.WriteLine("Reused calculation ID. Definition changes = 0. Actual tax = 20 (expected 10)");

static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? condition = null)
{
    if (!ok) throw new InvalidOperationException(condition);
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

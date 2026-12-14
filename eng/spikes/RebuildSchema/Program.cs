using System.Text.Json;
using System.Text.Json.Nodes;
using Immutive.StructuralView;

var a = new OptionA();
var b = new OptionB();
var accounts = new[]
{
    (Source: "line-v1", Key: 7, Rate: 10, Before: 10m, After: 15m),
    (Source: "product-v1", Key: 32, Rate: 8, Before: 48m, After: 64m)
};
var reports = accounts.Select(account =>
{
    var json = a.Save(account.Source, account.Key, account.Rate);
    Check(json == b.Save(account.Source, account.Key, account.Rate));
    Check(new OptionA().Restore(json).SaveSelection() == new OptionB().Restore(json).SaveSelection());
    return (account, json);
}).ToArray();

var first = reports[0].json;
void Reject(Action<JsonNode> change)
{
    var data = JsonNode.Parse(first)!;
    change(data);
    foreach (var restore in new Func<string, StructureSchema<Order>>[] { a.Restore, b.Restore })
    {
        try { restore(data.ToJsonString()); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { continue; }
        throw new InvalidOperationException("Invalid settings accepted.");
    }
}
Reject(d => d["Version"] = 2);
Reject(d => d["Source"] = "unknown");
Reject(d => d["Source"] = "product-v1");
Reject(d => d["Steps"]![0]!["Rule"] = "unknown");
Reject(d => d["Steps"]![0]!["Argument"] = "10");
Reject(d => d["Steps"]![0]!["Argument"] = -1);
Reject(d => d["Steps"]![0]!["Argument"] = 8);
Reject(d => d["Steps"]!.AsArray().Add(d["Steps"]![0]!.DeepClone()));
Reject(d => d["Selection"] = JsonNode.Parse(reports[1].json)!["Selection"]!.DeepClone());
Reject(d => d["Type"] = "Some.Order");
Reject(d => d["Getter"] = "custom");
Check(Order.Reads == 0);
Console.WriteLine("A/B: 11 invalid documents rejected per option. Reads = 0.");

var before = new Order(new(7, 31, 100m), new(8, 32, 600m));
var after = new Order(new(8, 32, 800m), new(7, 31, 150m));
foreach (var (account, json) in reports)
{
    foreach (var schema in new[] { new OptionA().Restore(json), new OptionB().Restore(json) })
    {
        Check(schema.Read(before).Values.Single().Value is decimal value && value == account.Before);
        var change = schema.Compare(before, after).Changes.Single();
        Check(change.Kind == StructureChangeKind.Modified && change.Path[^1].MemberId == "Tax" &&
            Equals(change.Before?.Value, account.Before) && Equals(change.After?.Value, account.After));
    }
    Console.WriteLine($"A/B: {account.Source} {account.Key} tax {account.Before} -> {account.After}");
}
Check(Order.Reads > 0);
foreach (var schema in new[] { new OptionA(true).Restore(first), new OptionB(true).Restore(first) })
    Check(schema.Read(before).Values.Single().Value is 20m);
Console.WriteLine("A/B: changed formula with same ID accepted. Tax = 20 (expected 10).");
Shipping.Run();

// 固定の項目で税率だけが入力ごとに違う場合、同じ定義と選択を使える。
var fixedSchema = StructureSchema.Define<AmountWithRate>("fixed-tax", b =>
    b.Scalar("Tax", x => x.Amount * x.Percent / 100m));
var taxOnly = fixedSchema.Select(fixedSchema.Field<decimal>("Tax"));
var savedFields = taxOnly.SaveSelection();
var result = fixedSchema.RestoreSelection(savedFields).Compare(new(100m, 8), new(100m, 10));
Check(result.Changes.Single() is { Before.Value: 8m, After.Value: 10m });
Console.WriteLine("One fixed schema, different rates: 8 -> 10");

static void Check(bool ok)
{
    if (!ok) throw new InvalidOperationException("Unexpected result.");
}

sealed record AmountWithRate(decimal Amount, int Percent);

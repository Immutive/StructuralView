using Immutive.StructuralView;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

[assembly: StructureDisplayResource(typeof(ValidationContracts.Common))]

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}

Check(!typeof(StructureSchema).Assembly.GetReferencedAssemblies().Any(a => a.Name!.Contains("Validation")) &&
    !typeof(StructureValidation).Assembly.GetReferencedAssemblies().Any(a => a.Name!.Contains("Editing")), "Dependencies");
Check(typeof(Window).GetMethod("__SVValidate_Ordered", BindingFlags.Static | BindingFlags.NonPublic) != null, "Missing bridge");
var shared = new Window(30, 20);
var order = new Order("", shared, [new(7, shared), new(9, new(-1, 5))]);
var generated = Order.StructureSchema.Validate(order);
var reflected = StructureSchema.From<Order>("order").Validate(order, useGeneratedRules: false);
static string[] Summary(StructureValidationResult r) => r.Issues.Select(i =>
    $"{i.Code}:{string.Join(",", i.Targets)}:{i.Warning}").Order().ToArray();
var expected = new[] {
    "RequiredAttribute:$/Name:False", "InvalidRange:$/Period/Start,$/Period/End:False",
    "InvalidRange:$/Rows/7/Period/Start,$/Rows/7/Period/End:False", "RangeAttribute:$/Rows/9/Period/Start:False"
};
Check(!generated.IsValid && Summary(generated).SequenceEqual(expected.Order()), string.Join(";", Summary(generated)));
Check(Summary(generated).SequenceEqual(Summary(reflected)), "Reflection parity");
var schema = Order.StructureSchema;
var good = new Order("Box", new(30, 40), []);
Check(schema.Validate(good).IsValid && schema.Validate(good).Issues.Count == 0, "Valid");
Check(schema.Validate(good with { Name = "hold" }).Issues is [{ Code: nameof(IValidatableObject) }], "Object rule");
Check(schema.Validate(good with { Name = "longname" }).Issues is [{ Code: "StringLengthAttribute" }], "Length");
Check(schema.Validate(good with { Name = "!" }).Issues is [{ Code: "RegularExpressionAttribute" }], "Pattern");
var warning = schema.Validate(good with { Period = new(0, 99) });
Check(warning.IsValid && warning.Issues is [{ Warning: true, Message: "Long" }], "Warning");
try
{
    StructureSchema.From<Bad>("bad").Validate(new(1));
    throw new Exception("Invalid rule ignored");
}
catch (InvalidOperationException e) when (e.Message.Contains("Invalid StructureRule")) { }
var group = new Container(new Dictionary<string, Window> { ["a/b"] = shared });
Check(StructureSchema.From<Container>("container").Validate(group).Issues.Single().Targets[0] == "$/Items/a~1b/Start", "Map key");
var badName = new Nickname("");
Check(StructureSchema.From<Nickname>("nick").Validate(badName).Issues.Single().Targets.Single() == "$/alias", "Member ID");
var ja = System.Globalization.CultureInfo.GetCultureInfo("ja-JP");
var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
Check(warning.Issues.Single().GetMessage(ja) == "時間帯が長すぎます" &&
    warning.Issues.Single().GetMessage(en) == "Long interval", "Localized warning");
foreach (var current in new[] { schema, StructureSchema.From<Order>("order") })
{
    Check(current.GetField<string>("Name").GetDisplayName(ja) == "名称", "Assembly label");
    var problems = current.Validate(order).Issues;
    Check(problems.First(x => x.Code == "RequiredAttribute").GetMessage(ja) == "名称は必須です" &&
        problems.First(x => x.Code == "InvalidRange").GetMessage(ja) == "順序エラー" &&
        problems.First(x => x.Code == "RangeAttribute").GetMessage(ja) ==
        problems.First(x => x.Code == "RangeAttribute").Message, "Assembly, type override and missing key");
}
ValidationContracts.TranslationAudit.Run();
SchemaIdentity.Check();
UseCase.Verified(50);
Console.WriteLine("Validation contracts passed");

[GenerateStructureSchema("order")]
public sealed record Order([property: Required, StringLength(5), RegularExpression("[a-zA-Z]+")] string Name,
    Window Period, Row[] Rows) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Name == "hold") yield return new("Hold", [nameof(Name)]);
    }
}

public sealed record Row([property: StructureSchemaKey] int Id, Window Period);

[StructureDisplayResource(typeof(ValidationContracts.Times))]
public sealed partial record Window([property: Range(0, 100)] int Start, int End)
{
    [StructureRule(nameof(Start), nameof(End), Code = "InvalidRange")]
    private static bool Ordered(int start, int end) => start < end;

    [StructureRule(nameof(End), Warning = true, ErrorMessage = "Long")]
    private static bool Short(int end) => end < 90;
}

public sealed record Bad(int X)
{
    [StructureRule(nameof(X))]
    private static bool Wrong(string x) => x != "";
}

public sealed record Container(Dictionary<string, Window> Items);
public sealed record Nickname([property: Required, StructureSchemaMemberId("alias")] string Name);

namespace ValidationContracts
{
    internal sealed class Common;
    internal sealed class Times;
}

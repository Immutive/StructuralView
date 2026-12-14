using System.Text.Json;
using System.Text.Json.Serialization;
using Immutive.StructuralView;

sealed record Line(int Number, int Product, decimal Amount);

sealed class Order(params Line[] lines)
{
    internal static int Reads { get; private set; }
    public IReadOnlyList<Line> Lines { get { Reads++; return lines; } }
}

sealed record Calculation(string Rule, int Percent);
sealed record OrderReport(int Version, string Match, Calculation[] Additions)
{
    // 設定から選べる操作と引数は注文アプリのコードで限定する。
    internal StructureSchema<Order> Build()
    {
        if (Version != 1) throw new InvalidDataException("Unsupported report version.");
        var source = StructureSchema.From<Order>("orders");
        var lines = source.Repeat<Line>(nameof(Order.Lines));
        var key = Match switch
        {
            "line-v1" => lines.Element.Field<int>(nameof(Line.Number)),
            "product-v1" => lines.Element.Field<int>(nameof(Line.Product)),
            _ => throw new InvalidDataException("Unknown matching rule.")
        };
        var schema = source.WithKey(lines, key, policyId: Match);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var addition in Additions)
        {
            if (addition is not { Rule: "tax-v1", Percent: >= 0 and <= 100 } || !used.Add(addition.Rule))
                throw new InvalidDataException("Unknown, invalid or duplicate calculation.");

            var contract = new StructureFieldContract(unitId: "JPY",
                calculationId: FormattableString.Invariant($"tax-v1/{addition.Percent}"));
            schema = schema.Extend(schema.Repeat(lines), "pricing", b => b.Scalar("Tax",
                line => line.Amount * addition.Percent / 100m, contract: contract));
        }
        return schema;
    }
}

sealed record SavedReport(OrderReport Report, JsonElement Definition, JsonElement Selection)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    internal static StructureDefinitionSnapshot Snapshot(StructureSchema<Order> schema)
        => schema.ExportStructure(t => t == typeof(int) ? "int32" : t == typeof(decimal) ? "decimal" :
            throw new InvalidDataException("Unknown value type."));

    internal static SavedReport Save(OrderReport report, StructureSchema<Order> selected)
        => new(report, JsonElement.Parse(Snapshot(selected).ToJson()), JsonElement.Parse(selected.SaveSelection()));

    internal string ToJson() => JsonSerializer.Serialize(this, Json);

    internal static StructureSchema<Order> Restore(string json)
    {
        var saved = JsonSerializer.Deserialize<SavedReport>(json, Json)
            ?? throw new InvalidDataException("Missing report.");
        var schema = saved.Report.Build();
        var previous = StructureDefinitionSnapshot.FromJson(saved.Definition.GetRawText());
        if (previous.Compare(Snapshot(schema)).Count != 0)
            throw new InvalidDataException("The order definition has changed.");
        return schema.RestoreSelection(saved.Selection.GetRawText());
    }
}

using System.Globalization;
using System.Numerics;

namespace Immutive.StructuralView.Formulas;

internal sealed record Rule(string Id, string Result, string Unit);

// 入力と出力は同じ階層に置く。明細ごとの計算は注文のスキーマに組み込む前に定義する。
internal sealed class FormulaScope<T, TNumber> where TNumber : unmanaged, IFloatingPoint<TNumber>
{
    private readonly object identity = new();
    private readonly StructureSchema<T> source;
    private readonly IReadOnlyDictionary<string, FormulaInputs<T, TNumber>.Input> allowed;

    internal FormulaScope(StructureSchema<T> source, Action<FormulaInputs<T, TNumber>> register)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(register);
        if (typeof(TNumber) != typeof(double) && typeof(TNumber) != typeof(decimal))
            throw new NotSupportedException("Only double and decimal formulas are supported.");
        if (source.IsSelected) throw new ArgumentException("Define calculations before selection.", nameof(source));
        this.source = source;
        var inputs = new FormulaInputs<T, TNumber>(source);
        register(inputs);
        allowed = inputs.Snapshot();
    }

    internal FieldNames Names(CultureInfo culture, Func<StructureFieldInfo, string>? label = null)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return new(identity, allowed.Values.Select(field =>
        {
            var name = label?.Invoke(field.Info) ?? field.Info.GetDisplayName(culture);
            return new Choice(field.Id, name, name);
        }));
    }

    internal BoundFormula<T, TNumber> Bind(string text, Rule rule, FieldNames? names = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule.Result);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule.Unit);
        names?.RequireOwner(identity);
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        var inputs = new List<StructureCalculationInput<T, TNumber>>();
        var fields = new List<FormulaField>();
        var expression = new Expression<TNumber>(text, reference =>
        {
            var id = names?.Resolve(reference) ?? reference.Name;
            if (!allowed.TryGetValue(id, out var item)) throw new FormulaException(Fault.UnknownField, reference.Offset);
            if (slots.TryGetValue(id, out var found)) return found;
            int slot = inputs.Count;
            if (slot >= 32) throw new FormulaException(Fault.Limit, reference.Offset);
            slots.Add(id, slot);
            inputs.Add(item.Bind(reference.Offset));
            fields.Add(FormulaField.Describe(id, item.Info));
            return slot;
        });
        var ids = fields.Select(field => field.Id).ToArray();
        var stable = expression.Format(i => FieldNames.Brackets(ids[i]));
        var contract = FormulaSignature.Contract(rule, source.Id, expression, fields.ToArray());
        var schema = source.WithCalculation<TNumber>(rule.Result, contract, expression.Evaluate, inputs.ToArray());
        return new(identity, rule, expression, ids, stable, contract, schema);
    }
}

internal sealed class BoundFormula<T, TNumber>(
    object identity, Rule rule, Expression<TNumber> expression, string[] ids, string stableText,
    StructureFieldContract contract, StructureSchema<T> schema)
    where TNumber : unmanaged, IFloatingPoint<TNumber>
{
    internal string StableText { get; } = stableText;
    internal Rule Rule { get; } = rule;
    internal StructureFieldContract Contract { get; } = contract;
    internal StructureSchema<T> Schema { get; } = schema;
    internal StructureSchema<T> Selected { get; } = schema.Select(schema.GetField<TNumber>(rule.Result));

    internal string Format(FieldNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        names.RequireOwner(identity);
        try { return expression.Format(i => names.Token(ids[i])); }
        catch (FormulaException e) when (e.Fault == Fault.Limit)
        {
            // 翻訳後も同じ画面で入力し直せるようにする。ID も収まらなければ上限を通知する。
            return expression.Format(i => "@" + FieldNames.Brackets(ids[i]));
        }
    }

    internal TNumber Evaluate(T input)
    {
        if (input is null) throw new FormulaException(Fault.Missing, 0);
        var result = Selected.Read(input).Values.Single();
        return result.Value is TNumber value ? value : throw new FormulaException(Fault.Missing, 0);
    }
}

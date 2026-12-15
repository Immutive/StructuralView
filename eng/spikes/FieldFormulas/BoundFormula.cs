using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Immutive.StructuralView;

enum Evaluation { SeparateRead, Shared }
readonly record struct Allowed(string Id, string[] Members, bool Nullable = false);
sealed record Rule(string Id, string Result, string Unit, int FunctionsVersion = 1);

/// <summary>アプリが選んだ一つの入力型・一つの数値型だけを式に公開する。</summary>
sealed class FormulaScope<T, TNumber> where TNumber : unmanaged, IFloatingPoint<TNumber>
{
    internal sealed record Input(string Id, StructureSelection<T> Field, StructureFieldInfo Info);
    private readonly object identity = new();
    private readonly Dictionary<string, Input> allowed = new(StringComparer.Ordinal);
    internal StructureSchema<T> Source { get; }

    internal FormulaScope(StructureSchema<T> source, params Allowed[] fields)
    {
        var used = new HashSet<(string, string)>();
        Source = source;
        foreach (var item in fields)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Id);
            if (item.Nullable) Add(item.Id, source.GetField<TNumber?>(item.Members));
            else Add(item.Id, source.GetField<TNumber>(item.Members));
        }

        void Add<TValue>(string id, StructureField<T, TValue> field)
        {
            var info = field.Info;
            if (!used.Add((info.SchemaId, info.Id))) throw new ArgumentException("Duplicate field.");
            allowed.Add(id, new(id, field, info));
        }
    }

    internal FieldNames Names(CultureInfo culture, Func<StructureFieldInfo, string>? customLabel = null)
    {
        string Label(StructureFieldInfo field) => customLabel?.Invoke(field) ?? field.GetDisplayName(culture);
        return new(identity, allowed.Values.Select(x =>
        {
            var label = Label(x.Info);
            var path = label;
            for (var p = Source.GetParent(x.Info); p is not null; p = Source.GetParent(p))
                path = Label(p) + " / " + path;
            return new Choice(x.Id, label, path);
        }));
    }

    internal BoundFormula<T, TNumber> Bind(string text, Rule rule, FieldNames? names = null,
        Evaluation mode = Evaluation.SeparateRead)
    {
        names?.RequireOwner(identity);
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        var dependencies = new List<Input>();
        var offsets = new List<int>();
        var expression = new Expression<TNumber>(text, reference =>
        {
            var id = names?.Resolve(reference) ?? reference.Name;
            if (!allowed.TryGetValue(id, out var item)) throw new FormulaException(Fault.UnknownField, reference.Offset);
            if (!slots.TryGetValue(id, out var index))
            {
                slots.Add(id, index = dependencies.Count);
                dependencies.Add(item);
                offsets.Add(reference.Offset);
            }
            return index;
        });
        return new(identity, Source, expression, rule, dependencies.ToArray(), offsets.ToArray(), mode);
    }
}

sealed class BoundFormula<T, TNumber> where TNumber : unmanaged, IFloatingPoint<TNumber>
{
    private readonly object identity;
    private readonly Expression<TNumber> expression;
    private readonly string[] ids;
    internal string StableText { get; }
    internal Rule Rule { get; }
    internal StructureFieldContract Contract { get; }
    internal StructureSchema<T> Schema { get; }
    internal StructureSchema<T> Selected { get; }

    internal BoundFormula(object identity, StructureSchema<T> source, Expression<TNumber> expression, Rule rule,
        FormulaScope<T, TNumber>.Input[] dependencies, int[] offsets, Evaluation mode)
    {
        this.identity = identity;
        this.expression = expression;
        Rule = rule;
        ids = dependencies.Select(x => x.Id).ToArray();
        StableText = expression.Format(i => FieldNames.Brackets(ids[i]));
        if (StableText.Length > Expression<TNumber>.MaxLength)
            throw new FormulaException(Fault.Limit, Expression<TNumber>.MaxLength);

        // ID の境界、型、バージョンも含めて符号化する。ゲッターの実装は推測しない。
        var encoded = JsonSerializer.SerializeToUtf8Bytes(new
        {
            rule, source.Id, Number = typeof(TNumber).Name, Program = expression.Normalize(),
            Inputs = dependencies.Select(x => new
            {
                x.Id, x.Info.SchemaId, Field = x.Info.Id, x.Info.Contract, Nullable = x.Info.ValueType == typeof(TNumber?)
            })
        });
        Contract = new(rule.Unit, rule.Id + "/" + Convert.ToHexString(SHA256.HashData(encoded)));
        if (mode == Evaluation.Shared)
        {
            // 同一階層の数値型だけを許可する。共有できない式の再取得は明示的に選ぶ。
            var inputs = Array.ConvertAll(dependencies, d => d.Field as StructureField<T, TNumber>
                ?? throw new NotSupportedException("Nullable inputs require a separate Read."));
            Schema = source.WithCalculation(rule.Result, Contract, expression.Evaluate, inputs);
        }
        else
        {
            var inputs = dependencies.Length == 0 ? null : source.Select(dependencies.Select(x => x.Field).ToArray());
            Schema = source.Extend(b => b.Scalar(rule.Result, x => ReadInputs(x, inputs, expression, offsets), contract: Contract));
        }
        Selected = Schema.Select(Schema.GetField<TNumber>(rule.Result));
    }

    internal string Format(FieldNames names)
    {
        names.RequireOwner(identity);
        return expression.Format(i => names.Token(ids[i]));
    }

    internal TNumber Evaluate(T input) => (TNumber)Selected.Read(input).Values.Single().Value!;

    private static TNumber ReadInputs(T input, StructureSchema<T>? inputs, Expression<TNumber> expression, int[] offsets)
    {
        Span<TNumber> values = stackalloc TNumber[offsets.Length];
        if (inputs is not null)
        {
            int i = 0;
            foreach (var field in inputs.Read(input).Values)
            {
                if (field.Status != StructureValueStatus.Present || field.Value is not TNumber value)
                    throw new FormulaException(Fault.Missing, offsets[i]);
                values[i++] = value;
            }
            if (i != offsets.Length) throw new FormulaException(Fault.Missing, offsets[i]);
        }
        return expression.Evaluate(values);
    }
}

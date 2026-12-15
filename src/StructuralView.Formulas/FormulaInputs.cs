using System.Numerics;

namespace Immutive.StructuralView.Formulas;

// 使用を許可した項目だけを登録する。実際に式から参照した項目だけが計算の入力になる。
internal sealed class FormulaInputs<T, TNumber>(StructureSchema<T> source)
    where TNumber : unmanaged, IFloatingPoint<TNumber>
{
    internal sealed record Input(string Id, StructureFieldInfo Info,
        Func<int, StructureCalculationInput<T, TNumber>> Bind);

    private readonly Dictionary<string, Input> fields = new(StringComparer.Ordinal);
    private readonly HashSet<(string Schema, string Field)> used = [];

    internal IReadOnlyDictionary<string, Input> Snapshot() => new Dictionary<string, Input>(fields, StringComparer.Ordinal);

    internal void Allow<TValue>(string id, StructureField<T, TValue> field)
        where TValue : unmanaged, INumberBase<TValue>
    {
        RequireExact<TValue>();
        Register(id, field, _ => StructureCalculationInput<T, TNumber>.From(field, TNumber.CreateChecked));
    }

    internal void Allow<TValue>(string id, StructureField<T, TValue?> field)
        where TValue : unmanaged, INumberBase<TValue>
    {
        RequireExact<TValue>();
        Register(id, field, offset => StructureCalculationInput<T, TNumber>.From(field,
            value => value.HasValue ? TNumber.CreateChecked(value.Value) : throw new FormulaException(Fault.Missing, offset)));
    }

    private void Register<TValue>(string id, StructureField<T, TValue> field,
        Func<int, StructureCalculationInput<T, TNumber>> bind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(field);
        var info = field.Info;
        if (source.GetParent(info) is not null || info.MemberId is null)
            throw new ArgumentException("Use a field directly on the current object.", nameof(field));
        // 入力ハンドルを取得した後に単位や規則を変更した場合も、使用時の契約で検査する。
        var current = source.GetField<TValue>(info.MemberId).Info;
        if (fields.ContainsKey(id) || !used.Add((current.SchemaId, current.Id)))
            throw new ArgumentException("Duplicate formula input or ID.", nameof(id));
        fields.Add(id, new(id, current, bind));
    }

    private static void RequireExact<TValue>()
    {
        // 判定は値によらない。例えば 1L が表せても、long 全体を double には変換できない。
        var from = typeof(TValue);
        var to = typeof(TNumber);
        if (from == to ||
            from == typeof(sbyte) || from == typeof(byte) || from == typeof(short) || from == typeof(ushort) ||
            from == typeof(int) || from == typeof(uint) ||
            (to == typeof(decimal) && (from == typeof(long) || from == typeof(ulong))) ||
            (to == typeof(double) && (from == typeof(float) || from == typeof(Half)))) return;
        throw new ArgumentException($"Cannot convert every {from.Name} to {to.Name} exactly.");
    }
}

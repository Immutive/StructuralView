using System.Reflection;

namespace Immutive.StructuralView;

// One preview per rule and placement. No instance or validation message is retained.
// 編集中の各配置と規則につき直近の入力と真偽だけを保持する。
internal sealed class RuleCache
{
    private readonly Dictionary<(Engine.StructurePath, MethodInfo), (object?[] Args, bool Valid)> entries = [];

    internal void Clear() => entries.Clear();

    internal bool TryRead(Engine.StructurePath path, MethodInfo rule, object?[] args, out bool valid)
    {
        valid = false;
        if (!entries.TryGetValue((path, rule), out var previous)) return false;
        for (int i = 0; i < args.Length; i++)
            if (!SameInput(previous.Args[i], args[i])) return false;
        valid = previous.Valid;
        return true;
    }

    internal void Store(Engine.StructurePath path, MethodInfo rule, object?[] args, bool valid)
    {
        // Keys of deleted rows must not grow the cache indefinitely in a long-lived session.
        if (entries.Count >= 1024) entries.Clear();
        entries[(path, rule)] = (args, valid);
    }

    // Distinguish signed zero, NaN payloads and decimal scale. Unknown structs are rechecked.
    // 値等価でも規則から区別できる表現は再評価する。
    internal static bool SameInput(object? left, object? right)
    {
        if (ReferenceEquals(left, right)) return true;
        return (left, right) switch
        {
            (double x, double y) => BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y),
            (float x, float y) => BitConverter.SingleToInt32Bits(x) == BitConverter.SingleToInt32Bits(y),
            (decimal x, decimal y) => decimal.GetBits(x).AsSpan().SequenceEqual(decimal.GetBits(y)),
            (bool or char or byte or sbyte or short or ushort or int or uint or long or ulong or Enum, _) => left.Equals(right),
            _ => false
        };
    }
}

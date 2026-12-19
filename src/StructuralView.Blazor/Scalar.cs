using System.Globalization;
using System.Numerics;

namespace Immutive.StructuralView.Blazor;

// Text entry deliberately avoids grouping separators and lossy display rounding.
internal static class Scalar<V>
{
    internal static readonly Type Type = Nullable.GetUnderlyingType(typeof(V)) ?? typeof(V);
    internal static readonly bool Supported = Type.IsEnum || Type == typeof(string) ||
        Type == typeof(Guid) || Type == typeof(DateOnly) || Type == typeof(TimeOnly) ||
        Type == typeof(TimeSpan) || Type == typeof(DateTimeOffset) || Type == typeof(BigInteger) ||
        Type == typeof(Int128) || Type == typeof(UInt128) || Type == typeof(Half) ||
        System.Type.GetTypeCode(Type) is >= TypeCode.Boolean and <= TypeCode.DateTime;

    internal static string Format(V v, CultureInfo culture) => v switch
    {
        null => "",
        DateTime t => t.ToString("O", culture),
        DateTimeOffset t => t.ToString("O", culture),
        DateOnly d => d.ToString("O", culture),
        TimeOnly t => t.ToString("O", culture),
        IFormattable f => f.ToString(null, culture),
        _ => v.ToString() ?? ""
    };

    internal static (bool, V) Parse(string s, CultureInfo culture)
    {
        const NumberStyles number = NumberStyles.Float;
        try
        {
            object? v = Type == typeof(string) ? s :
                Type == typeof(decimal) ? decimal.Parse(s, number, culture) :
                Type == typeof(double) ? double.Parse(s, number, culture) :
                Type == typeof(float) ? float.Parse(s, number, culture) :
                Type == typeof(Half) ? Half.Parse(s, number, culture) :
                Type == typeof(Int128) ? Int128.Parse(s, culture) :
                Type == typeof(UInt128) ? UInt128.Parse(s, culture) :
                Type == typeof(BigInteger) ? BigInteger.Parse(s, culture) :
                Type == typeof(DateTime) ? DateTime.Parse(s, culture, DateTimeStyles.RoundtripKind) :
                Type == typeof(DateTimeOffset) ? DateTimeOffset.Parse(s, culture) :
                Type == typeof(DateOnly) ? DateOnly.Parse(s, culture) :
                Type == typeof(TimeOnly) ? TimeOnly.Parse(s, culture) :
                Type == typeof(TimeSpan) ? TimeSpan.Parse(s, culture) :
                Type == typeof(Guid) ? Guid.Parse(s) :
                Type.IsEnum ? Enum.Parse(Type, s) : Convert.ChangeType(s, Type, culture);
            if (v is double d && !double.IsFinite(d) || v is float f && !float.IsFinite(f) ||
                v is Half h && !Half.IsFinite(h) ||
                Type.IsEnum && !Type.IsDefined(typeof(FlagsAttribute), false) && !Enum.IsDefined(Type, v!))
                return (false, default!);
            return (true, (V)v!);
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
        {
            return (false, default!);
        }
    }
}

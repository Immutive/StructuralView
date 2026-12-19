using System.Globalization;

namespace Immutive.StructuralView.Blazor;

// Use the underlying width, including the sign bit. A toggle must preserve unknown bits.
internal static class Flags
{
    private static ulong Bits(Type type, object value) =>
        ulong.Parse(Enum.Format(type, value, "X"), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    internal static IEnumerable<(string Name, ulong Bit)> Options(Type type)
    {
        var seen = new HashSet<ulong>();
        foreach (var value in Enum.GetValues(type))
        {
            var bit = Bits(type, value);
            if (bit != 0 && (bit & (bit - 1)) == 0 && seen.Add(bit)) yield return (value.ToString()!, bit);
        }
    }

    internal static ulong Read(Type type, EditorInput input) =>
        Enum.TryParse(type, input.Text, out var value) ? Bits(type, value) : 0;

    internal static void Toggle(Type type, EditorInput input, ulong bit, bool selected)
    {
        ulong current = Read(type, input);
        input.Input(Enum.ToObject(type, selected ? current | bit : current & ~bit).ToString()!);
    }
}

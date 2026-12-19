using System.Text;

namespace Immutive.StructuralView.Editing;

/// <summary>A frozen rectangle in display order. Recreate it after selection or baseline changes.</summary>
public sealed class EditRange
{
    private readonly EditCell[][] rows;

    public EditRange(IEnumerable<IEnumerable<EditCell>> selection)
    {
        rows = selection.Select(row => row.ToArray()).ToArray();
        if (rows.Length == 0 || rows[0].Length == 0 || rows.Any(r => r.Length != rows[0].Length))
            throw new ArgumentException("Expected a nonempty rectangle.", nameof(selection));
    }

    public string? Copy()
    {
        try
        {
            if (rows.Any(row => row.Any(cell => !cell.Access.CanCopy))) return null;
            return string.Join("\r\n", rows.Select(row => string.Join("\t", row.Select(Encode))));
        }
        catch (StaleEditException) { return null; }
    }

    private static bool Unsafe(string s)
    {
        var rest = s.AsSpan().TrimStart();
        return s.StartsWith('\'') || s.StartsWith('\t') || s.StartsWith('\r') || s.StartsWith('\n') ||
            (!rest.IsEmpty && rest[0] is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠');
    }

    private static string Encode(EditCell cell)
    {
        var s = cell.Text!;
        // Only a valid numeric negative may start with a formula prefix without protection.
        if (Unsafe(s) && (cell.IsText || cell.IsInvalid || !s.StartsWith('-') ||
            !decimal.TryParse(s, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _))) s = "'" + s;
        return s.Length == 0 || s.IndexOfAny(['\t', '\r', '\n', '"']) >= 0
            ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    internal sealed class Rejected(PasteResult reason) : Exception
    {
        internal PasteResult Reason => reason;
    }

    internal void Apply(Draft draft, string text)
    {
        var inputs = Decode(text, rows.Length, rows[0].Length);
        if (inputs.Count != rows.Length || inputs.Any(r => r.Count != rows[0].Length))
            throw new Rejected(PasteResult.Shape);
        void Check()
        {
            foreach (var row in rows)
                foreach (var cell in row)
                {
                    if (cell.Owner != draft) throw new Rejected(PasteResult.Stale);
                    if (!cell.Access.CanEdit) throw new Rejected(PasteResult.Denied);
                }
        }
        Check();
        var destinations = new HashSet<string>(StringComparer.Ordinal);
        if (rows.Any(row => row.Any(cell => !destinations.Add(cell.Address))))
            throw new Rejected(PasteResult.Shape);
        for (int i = 0; i < rows.Length; i++)
            for (int j = 0; j < rows[i].Length; j++)
            {
                var value = inputs[i][j];
                var cell = rows[i][j];
                if (cell.IsText && value.StartsWith('\'') && Unsafe(value[1..])) value = value[1..];
                if (!cell.Stage(value)) throw new Rejected(PasteResult.Invalid);
            }
        Check(); // Evaluate against the complete candidate, independent of column order.
    }

    private static List<List<string>> Decode(string text, int height, int width)
    {
        var result = new List<List<string>>();
        var row = new List<string>();
        int i = 0;
        while (true)
        {
            if (result.Count >= height || row.Count >= width) throw new Rejected(PasteResult.Shape);
            var value = new StringBuilder();
            if (i < text.Length && text[i] == '"')
            {
                i++;
                while (true)
                {
                    if (i == text.Length) throw new Rejected(PasteResult.Shape);
                    var c = text[i++];
                    if (c != '"') { value.Append(c); continue; }
                    if (i == text.Length || text[i] != '"') break;
                    value.Append('"');
                    i++;
                }
                if (i < text.Length && text[i] is not ('\t' or '\r' or '\n')) throw new Rejected(PasteResult.Shape);
            }
            else
            {
                while (i < text.Length && text[i] is not ('\t' or '\r' or '\n')) value.Append(text[i++]);
            }
            row.Add(value.ToString());
            if (i < text.Length && text[i] == '\t') { i++; continue; }
            result.Add(row);
            if (i == text.Length) return result;
            if (text[i++] == '\r' && i < text.Length && text[i] == '\n') i++;
            if (i == text.Length) return result;
            row = new();
        }
    }
}

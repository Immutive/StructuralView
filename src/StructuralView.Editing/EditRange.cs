using Immutive.StructuralView.Inputs;

namespace Immutive.StructuralView.Editing;

/// <summary>A frozen rectangle in display order. Recreate it after selection or baseline changes.</summary>
public sealed class EditRange
{
    private readonly EditCell[][] rows;

    /// <summary>Capture a nonempty rectangle of cells in display order.</summary>
    public EditRange(IEnumerable<IEnumerable<EditCell>> selection)
    {
        rows = selection.Select(row => row.ToArray()).ToArray();
        if (rows.Length == 0 || rows[0].Length == 0 || rows.Any(r => r.Length != rows[0].Length))
            throw new ArgumentException("Expected a nonempty rectangle.", nameof(selection));
    }

    /// <summary>Encode tab-separated cells, or return null if any cell forbids copying or is stale.</summary>
    public string? Copy()
    {
        try
        {
            if (rows.Any(row => row.Any(cell => !cell.Access.CanCopy))) return null;
            return string.Join("\r\n", rows.Select(row => string.Join("\t", row.Select(cell =>
                ClipboardText.Encode(cell.Text!, cell.IsText || cell.IsInvalid)))));
        }
        catch (StaleEditException) { return null; }
    }

    internal sealed class Rejected(PasteResult reason) : Exception
    {
        internal PasteResult Reason => reason;
    }

    internal void Apply(Draft draft, string text)
    {
        var inputs = ClipboardText.Decode(text, rows.Length, rows[0].Length);
        if (inputs == null || inputs.Count != rows.Length || inputs.Any(r => r.Count != rows[0].Length))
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
                if (cell.IsText && value.StartsWith('\'') && ClipboardText.Unsafe(value[1..])) value = value[1..];
                if (!cell.Stage(value)) throw new Rejected(PasteResult.Invalid);
            }
        Check(); // Evaluate against the complete candidate, independent of column order.
    }
}

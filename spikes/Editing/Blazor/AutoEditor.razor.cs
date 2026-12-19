using System.Text;
using Immutive.StructuralView.Editing;
using Microsoft.JSInterop;

namespace Immutive.StructuralView.Blazor;

public partial class AutoEditor
{
    private string clipboardStatus = "";
    private IEnumerable<Cell> Editable(Table table, Row row) =>
        Arrange(table.Id, row.Cells).OfType<Cell>().Where(c => c.TrySet != null);

    private async Task Copy(Table table)
    {
        var lines = Enumerable.Range(0, table.Count).Select(index =>
            string.Join("\t", Editable(table, table.At(index)).Where(c => Access(table.Id,c.Id) is { Read: true, Copy: true }).Select(cell => Encode(cell.Value))));
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", string.Join("\r\n", lines));
            clipboardStatus = T("コピーしました", "Copied");
        }
        catch (JSException)
        {
            clipboardStatus = T("クリップボードに書き込めません", "Clipboard unavailable");
        }
    }

    private static string Encode(object? value)
    {
        var text = Text(value);
        // Never emit user-entered formula prefixes as spreadsheet expressions.
        if (value is string && text.TrimStart() is [var first, ..] && "=+-@".Contains(first))
            text = "'" + text;
        return text.IndexOfAny(['\t','\r','\n','"']) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private void Paste(Table table, string? packet)
    {
        clipboardStatus = T("貼り付けできません。範囲と入力値を確認してください。", "Paste rejected. Check range and values.");
        if (busy || packet == null) return;
        int split = packet.IndexOf('\n');
        if (split < 0) return;
        var path = packet[..split].Split('/');
        if (path.Length != 3 || path[0] != table.Id || !int.TryParse(path[1], out int token)) return;
        int first = table.Locate(token);
        if (first < 0 || !TryParse(packet[(split + 1)..], out var rows) || rows.Count > table.Count - first) return;

        // Freeze all row bindings before editing. A sort key or filter may change.
        var edits = new List<(string Key, Cell Cell, string Value)>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = table.At(first + i);
            var columns = Editable(table, row).ToArray();
            int start = Array.FindIndex(columns, c => c.Id == path[2]);
            if (start < 0 || rows[i].Length > columns.Length - start) return;
            for (int j = 0; j < rows[i].Length; j++)
            {
                var cell = columns[start + j];
                if (Access(table.Id,cell.Id) is not { Read: true, Edit: true }) return;
                var value = rows[i][j];
                if (!Model.Accept(cell, value) || cell.CanSet?.Invoke(value) != true) return;
                edits.Add(($"{table.Id}/{row.Token}/{cell.Id}", cell, value));
            }
        }
        foreach (var edit in edits) Input(edit.Key, edit.Cell, edit.Value);
        clipboardStatus = T($"{edits.Count} セルを貼り付けました", $"Pasted {edits.Count} cells");
    }

    private static bool TryParse(string text, out List<string[]> rows)
    {
        rows = [];
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false, closed = false;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i == text.Length && (quoted || (i > 0 && text[i - 1] is '\r' or '\n'))) break;
            char c = i == text.Length ? '\n' : text[i];
            if (quoted)
            {
                if (c != '"') field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else { quoted = false; closed = true; }
            }
            else if (c is '\t' or '\r' or '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                closed = false;
                if (c == '\t') continue;
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                if (rows.Count > 0 && row.Count != rows[0].Length) return false;
                rows.Add(row.ToArray());
                row.Clear();
            }
            else if (closed) return false;
            else if (c == '"' && field.Length == 0) quoted = true;
            else field.Append(c);
        }
        return !quoted && rows.Count != 0;
    }
}

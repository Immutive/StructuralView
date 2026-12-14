namespace Immutive.StructuralView.Engine;

internal static partial class TableRenderer
{
    // Buffer only the explicit table formats. The input and its comparison stay tree-shaped.
    // Identity comes from the origin; two independently translated names can be equal.
    private readonly record struct ValuePair(string? Before, string Value, string? Status, bool Changed = false);

    private sealed class ItemTable(Output output, ReportWriter writer, StructureTableShape shape)
    {
        private sealed class Line(string name)
        {
            internal string Name { get; } = name;
            internal Dictionary<int, ValuePair> Cells { get; } = [];
        }
        private sealed class Section(string label, bool repeated)
        {
            internal string Label { get; } = label;
            internal bool Repeated { get; } = repeated;
            internal Dictionary<StructurePath, int> Columns { get; } = [];
            internal List<string> Headings { get; } = [];
            internal Dictionary<StructurePath, Line> Lines { get; } = [];
        }
        private readonly Dictionary<(StructurePath, bool), Section> sections = [];

        internal static bool HasCell(ProjectedNode node, Change? change) =>
            node.Origin.Node is StructureNode.Scalar || node.ChildCount == 0 || change is not null;

        private static RenderPathIndex.Entry? Element(RenderPathIndex.Entry entry)
        {
            for (var e = entry; e is not null; e = e.Parent)
                if (e.Row.Origin.Node.Segment is PathSegment.Index or PathSegment.Key)
                    return e;
            return null;
        }

        internal void Add(RenderPaths paths, RenderPathIndex.Entry entry, ValuePair cell,
            RenderPaths? prior = null, RenderPathIndex.Entry? before = null)
        {
            // A nested list owns a separate section. Never multiply unrelated lists.
            var element = Element(entry);
            var section = element?.Parent;
            if (element is null && output.Layout is RenderLayout.Grouped group)
                section = RenderPaths.Group(entry, group.Depth);
            var scope = section?.Row.Origin.Path ?? StructurePath.Root;
            var row = element?.Row.Origin.Path ?? scope;
            var key = (scope, element is not null);
            if (!sections.TryGetValue(key, out var table))
            {
                var label = section is null ? output.Labels.Root : paths.Path(section);
                sections.Add(key, table = new(label, element is not null));
            }
            if (!table.Lines.TryGetValue(row, out var line))
            {
                var name = element is null ? table.Label : paths.Path(element, element.Depth);
                if (element is not null && prior is not null && before is not null && Element(before) is { } left)
                {
                    var old = prior.Path(left, left.Depth);
                    if (name != old) name = $"{old} {output.Labels.InlineSeparator} {name}";
                }
                table.Lines.Add(row, line = new(name));
            }
            var relative = entry.Row.Origin.Path.RelativeTo(row);
            if (!table.Columns.TryGetValue(relative, out var index))
            {
                index = table.Columns.Count;
                table.Columns.Add(relative, index);
                var skip = element?.Depth ?? section?.Depth ?? 0;
                table.Headings.Add(relative.IsRoot ? output.Labels.Value : paths.Path(entry, skip));
            }
            if (!line.Cells.TryAdd(index, cell))
                throw new InvalidOperationException("Two visible values occupy the same table position.");
        }

        internal void Write()
        {
            foreach (var table in sections.Values)
            {
                bool grouped = output.Layout is RenderLayout.Grouped || sections.Count > 1;
                if (grouped) writer.Heading(table.Label);
                var first = table.Repeated ? (grouped ? output.Labels.Key : table.Label) : output.Labels.Item;
                if (shape == StructureTableShape.Long)
                {
                    var key = table.Repeated ? first : output.Labels.Root;
                    var labels = output.Labels;
                    var comparison = table.Lines.Values.First().Cells.Values.First().Before is not null;
                    if (comparison) writer.Header(key, labels.Item, labels.Before, labels.After, labels.Change);
                    else writer.Header(key, labels.Item, labels.Value);
                    foreach (var line in table.Lines.Values)
                        foreach (var (index, cell) in line.Cells)
                        {
                            var field = writer.Escape(table.Headings[index]);
                            if (cell.Before is { } prior)
                                writer.Row(writer.Escape(line.Name), field, prior, cell.Value, cell.Status!);
                            else writer.Row(writer.Escape(line.Name), field, cell.Value);
                        }
                    writer.End();
                    continue;
                }
                writer.Header([first, .. table.Headings]);
                var row = new string[table.Headings.Count];
                var absent = writer.State(output.Labels.NotProjected);
                foreach (var line in table.Lines.Values)
                {
                    for (int i = 0; i < row.Length; i++)
                    {
                        if (!line.Cells.TryGetValue(i, out var pair)) { row[i] = absent; continue; }
                        row[i] = pair.Before is { } old
                            ? $"{old} {writer.Escape(output.Labels.InlineSeparator)} {pair.Value}" : pair.Value;
                        if (pair.Changed) row[i] += $" ({pair.Status})";
                    }
                    writer.Row(writer.Escape(line.Name), row);
                }
                writer.End();
            }
        }
    }
}

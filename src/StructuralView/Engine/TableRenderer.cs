namespace Immutive.StructuralView.Engine;

internal static partial class TableRenderer
{
    internal static void Write(ProjectedNode? root, ReportWriter writer, PresentationContext context,
        RenderConfiguration? configuration)
    {
        var output = new Output(writer, context, configuration, comparison: false);
        if (root is null)
        {
            writer.Note(output.Labels.NoVisibleRows);
            return;
        }
        var presentation = configuration?.Presentation;
        var paths = new RenderPaths(context, presentation, output.Labels, output.PathFormat);
        var cursor = new RenderPathIndex.Cursor();
        var table = output.Layout.TableShape != StructureTableShape.Path
            ? new ItemTable(output, writer, configuration?.ColumnRules) : null;
        foreach (var (node, depth) in root.EnumerateRows())
        {
            var entry = cursor.MoveTo(node, depth);
            if (depth == 0 && !node.ChildArray.IsEmpty && node.Origin.Node is StructureNode.Group) continue;
            if (table is not null)
            {
                if (ItemTable.HasCell(node, null))
                    table.Add(paths, entry, new(null, output.Cell(RenderCell.From(node, node.Origin.Node, context, presentation)), null));
                continue;
            }
            string name = output.Name(paths, entry);
            string value = output.Cell(RenderCell.From(node, node.Origin.Node, context, presentation));
            if (output.Layout is StructureLayout.Tree)
                writer.ListItem(Math.Max(0, depth - 1), name, value);
            else
                writer.Row(name, value);
        }
        table?.Write(single: true);
        writer.End();
    }

    internal static void Write(ProjectedComparison comparison, ReportWriter writer,
        PresentationContext context, RenderConfiguration? configuration)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var output = new Output(writer, context, configuration, comparison: true);
        var labels = output.Labels;
        var table = output.Layout.TableShape != StructureTableShape.Path
            ? new ItemTable(output, writer, configuration?.ColumnRules) : null;
        var before = configuration?.BeforePresentation ?? configuration?.Presentation;
        var after = configuration?.AfterPresentation ?? configuration?.Presentation;
        var order = configuration?.RowOrder ?? ComparisonRowOrder.After;
        int? maxDepth = configuration?.ChangedSubtrees switch
        {
            SubtreeExpansion.Expanded => null,
            SubtreeExpansion.DepthLimited limited => limited.MaxDepth,
            _ => 0
        };
        var selection = RenderSubtreeFilter.Select(comparison, maxDepth, order);
        var rows = selection.Rows;
        // The preferred side stays in preorder. Suppression can remove an
        // intermediate row, so verify both sides when any rows were omitted.
        bool complete = selection.OmittedEvents.Length == 0;
        var leftIndex = complete && order == ComparisonRowOrder.Before
            ? new RenderPathIndex.Cursor() : new RenderPathIndex.Cursor(comparison.Before, rows, before: true);
        var rightIndex = complete && order == ComparisonRowOrder.After
            ? new RenderPathIndex.Cursor() : new RenderPathIndex.Cursor(comparison.After, rows, before: false);
        var left = new RenderPaths(context, before, labels, output.PathFormat);
        var right = new RenderPaths(context, after, labels, output.PathFormat);
        var omitted = selection.OmittedEvents.ToHashSet(ReferenceEqualityComparer.Instance);
        // Skipped group roots have no direct event and cannot affect the summary.
        var summary = RenderEventSummary.Create(comparison, rows);
        bool rendered = false;
        foreach (var row in rows)
        {
            var b = row.Before is { } bn ? leftIndex.MoveTo(bn, row.BeforeDepth!.Value) : null;
            var a = row.After is { } an ? rightIndex.MoveTo(an, row.AfterDepth!.Value) : null;
            if ((row.BeforeDepth == 0 || row.AfterDepth == 0) &&
                row.Before?.DirectChange is null && row.After?.DirectChange is null &&
                row.Before?.Origin.Node is not StructureNode.Scalar && row.After?.Origin.Node is not StructureNode.Scalar)
                continue;
            string? pathOverride = null;
            if (table is not null && b is not null && a is not null)
            {
                if (!ItemTable.HasOutput(a.Row) && !ItemTable.HasOutput(b.Row))
                    continue;
                table.Match(left, b, right, a);
            }
            else if (table is null && b is not null && a is not null)
            {
                var bp = left.Path(b);
                var ap = right.Path(a);
                if (!b.SamePlacement(a) || bp != ap)
                    pathOverride = string.Format(context.Culture, labels.PathTransitionFormat,
                        labels.Before, bp, labels.After, ap);
                else if (output.Layout is StructureLayout.Flat { UseFullPath: true })
                    pathOverride = ap;
            }
            bool useLeft = a is null || (order == ComparisonRowOrder.Before && b is not null);
            var paths = useLeft ? left : right;
            var entry = (useLeft ? b : a)!;
            bool secondaryOnly = useLeft != (order == ComparisonRowOrder.Before);
            if (table is null && secondaryOnly && output.Layout is StructureLayout.Tree or StructureLayout.Grouped)
                pathOverride = string.Format(context.Culture, labels.OtherPathFormat,
                    useLeft ? labels.Before : labels.After, paths.Path(entry));
            var direct = row.After?.DirectChange ?? row.Before?.DirectChange;
            if (table is not null && !ItemTable.HasCell(entry.Row, direct)) continue;
            rendered = true;
            string name = table is null ? output.Name(paths, entry, pathOverride) : "";
            var pair = RenderCellPair.From(row, context, before, after);
            string status = Status(row, pair, labels, direct is not null && omitted.Remove(direct));
            string oldValue = output.Cell(pair.Before);
            string newValue = output.Cell(pair.After);
            if (table is not null)
            {
                table.Add(paths, entry, new(oldValue, newValue, writer.Escape(status), direct is not null),
                    useLeft ? null : left, b);
            }
            else if (output.Inline)
                writer.Row(name, $"{oldValue} {writer.Escape(labels.InlineSeparator)} {newValue}", writer.Escape(status));
            else
                writer.Row(name, oldValue, newValue, writer.Escape(status));
        }
        table?.Write();
        if (!rendered)
            writer.Note(comparison.Changes.Count == 0 ? labels.NoChanges : labels.NoVisibleRows);
        writer.End();
        Note(labels.CollapsedEventsFormat, omitted.Count);
        Note(labels.HiddenChangesFormat, summary.Hidden);
        Note(labels.PartiallyVisibleChangesFormat, summary.Partial);
        Note(labels.UnrepresentedChangesFormat, summary.UnrepresentedVisible);

        void Note(string format, int count)
        {
            if (count > 0) writer.Note(string.Format(context.Culture, format, count));
        }
    }

    internal static string Status(ComparisonRow row, RenderCellPair pair, RenderLabelSet labels, bool collapsed)
    {
        var direct = row.After?.DirectChange ?? row.Before?.DirectChange;
        var source = (row.After ?? row.Before)!;
        string status = direct switch
        {
            Change.Added => labels.Added,
            Change.Removed => labels.Removed,
            Change.Modified => labels.Modified,
            Change.Reordered => labels.Reordered,
            _ when source.Source.RelatedChange is null && source.Role == ProjectionRole.Node
                => labels.Unchanged,
            _ => ""
        };
        if (pair.HasDisplayCollision) status += $" ({labels.DisplayCollision})";
        if (collapsed) status += $" ({labels.Collapsed})";
        return status;
    }

    internal static string StateLabel(RenderCellKind kind, RenderLabelSet labels) => kind switch
    {
        RenderCellKind.Null => labels.Null,
        RenderCellKind.EmptyString => labels.EmptyString,
        RenderCellKind.Group => labels.Group,
        RenderCellKind.EmptyGroup => labels.EmptyGroup,
        RenderCellKind.Missing => labels.Missing,
        RenderCellKind.NotProjected => labels.NotProjected,
        _ => throw new InvalidOperationException("Unknown render state.")
    };

    private sealed class Output
    {
        private readonly ReportWriter writer;
        private readonly bool comparison;
        private static readonly StructureLayout DefaultComparison = new StructureLayout.Flat();
        private static readonly StructureLayout DefaultTree = new StructureLayout.Tree();
        internal StructureLayout Layout { get; }
        internal bool Inline { get; }
        internal PathFormatConfiguration PathFormat { get; }
        private ProjectedNode? currentGroup;
        private bool started;
        private string? groupState;
        internal RenderLabelSet Labels { get; }

        internal Output(ReportWriter writer, PresentationContext context, RenderConfiguration? configuration, bool comparison)
        {
            ArgumentNullException.ThrowIfNull(context);
            this.writer = writer;
            this.comparison = comparison;
            Layout = configuration?.Layout ?? (comparison ? DefaultComparison : DefaultTree);
            Inline = comparison && configuration?.ValueLayout is ComparisonValueLayout.Inline;
            if (configuration?.Labels is { } labels)
            {
                Labels = labels(context.UICulture) ?? throw new ArgumentException("Missing render labels.", nameof(configuration));
                Labels.Validate();
            }
            else Labels = RenderLabelSet.FromCulture(context.UICulture);
            PathFormat = configuration?.PathFormat is { } pathFormat
                ? pathFormat(context.UICulture) ?? throw new ArgumentException("Missing path format.", nameof(configuration))
                : new PathFormatConfiguration();
            ArgumentNullException.ThrowIfNull(PathFormat.Separator);
            ArgumentNullException.ThrowIfNull(PathFormat.SegmentPrefix);
            ArgumentNullException.ThrowIfNull(PathFormat.SegmentSuffix);
        }

        internal string Name(RenderPaths paths, RenderPathIndex.Entry entry, string? pathOverride = null)
        {
            int skip = 0;
            if (Layout is StructureLayout.Grouped grouped)
            {
                var group = RenderPaths.Group(entry, grouped.Depth);
                if (!ReferenceEquals(currentGroup, group.Row))
                {
                    if (started) writer.End();
                    writer.Heading(paths.Path(group));
                    Header();
                    currentGroup = group.Row;
                }
                skip = group.Depth;
            }
            else if (!started && (comparison || Layout is not StructureLayout.Tree)) Header();
            if (Layout is StructureLayout.Tree or StructureLayout.Flat { UseFullPath: false }) skip = entry.Depth;
            string name = writer.Escape(pathOverride ?? paths.Path(entry, skip));
            if (Layout is StructureLayout.Tree && comparison && entry.Depth > 1 && pathOverride is null)
                return string.Concat(Enumerable.Repeat("&#160;&#160;", entry.Depth - 1)) + name;
            return name;
        }

        private void Header()
        {
            if (!comparison)
                writer.Header(Labels.Item, Labels.Value);
            else if (Inline)
                writer.Header(Labels.Item, Labels.Value, Labels.Change);
            else
                writer.Header(Labels.Item, Labels.Before, Labels.After,
                    Labels.Change);
            started = true;
        }

        internal string Cell(RenderCell cell)
        {
            // Group state is literal per writer and label set. Scalar text
            // and presentation callbacks still belong to the individual row.
            if (cell.Kind == RenderCellKind.Group && cell.Text is null)
                return groupState ??= writer.State(Labels.Group);
            string text = writer.Escape(cell.Text ?? "");
            if (cell.Kind == RenderCellKind.Value) return text;
            var label = StateLabel(cell.Kind, Labels);
            var state = writer.State(label);
            return text.Length == 0 ? state : $"{text} ({state})";
        }
    }
}

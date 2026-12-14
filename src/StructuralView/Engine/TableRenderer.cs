namespace Immutive.StructuralView.Engine;

internal static class TableRenderer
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
        foreach (var (node, depth) in root.EnumerateRows())
        {
            var entry = cursor.MoveTo(node, depth);
            if (depth == 0 && !node.ChildArray.IsEmpty && node.Origin.Node is StructureNode.Group) continue;
            string name = output.Name(paths, entry);
            var cell = RenderCell.From(node, node.Origin.Node, context, presentation);
            writer.Single(name, output.Cell(cell), node, depth, cell, output.Layout is RenderLayout.Tree);
        }
        writer.End();
    }

    internal static void Write(ProjectedComparison comparison, ReportWriter writer,
        PresentationContext context, RenderConfiguration? configuration)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var output = new Output(writer, context, configuration, comparison: true);
        var labels = output.Labels;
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
            rendered = true;
            string? pathOverride = null;
            if (b is not null && a is not null)
            {
                var bp = left.Path(b);
                var ap = right.Path(a);
                if (!b.SamePlacement(a) || bp != ap)
                    pathOverride = string.Format(context.Culture, labels.PathTransitionFormat,
                        labels.Before, bp, labels.After, ap);
                else if (output.Layout is RenderLayout.Flat { UseFullPath: true })
                    pathOverride = ap;
            }
            bool useLeft = a is null || (order == ComparisonRowOrder.Before && b is not null);
            var paths = useLeft ? left : right;
            var entry = (useLeft ? b : a)!;
            bool secondaryOnly = useLeft != (order == ComparisonRowOrder.Before);
            if (secondaryOnly && output.Layout is RenderLayout.Tree or RenderLayout.Grouped)
                pathOverride = string.Format(context.Culture, labels.OtherPathFormat,
                    useLeft ? labels.Before : labels.After, paths.Path(entry));
            string name = output.Name(paths, entry, pathOverride);
            var pair = RenderCellPair.From(row, context, before, after);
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
            if (direct is not null && omitted.Remove(direct)) status += $" ({labels.Collapsed})";
            string oldValue = output.Cell(pair.Before);
            string newValue = output.Cell(pair.After);
            if (output.Inline)
                writer.Row(name, $"{oldValue} {writer.Escape(labels.InlineSeparator)} {newValue}", writer.Escape(status));
            else
                writer.Pair(name, oldValue, newValue, writer.Escape(status), row, pair, direct);
        }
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

    private sealed class Output
    {
        private readonly ReportWriter writer;
        private readonly bool comparison;
        internal RenderLayout Layout { get; }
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
            Layout = configuration?.Layout ?? (comparison ? new RenderLayout.Flat() : new RenderLayout.Tree());
            if (Layout is RenderLayout.Grouped { Depth: < 1 })
                throw new ArgumentOutOfRangeException(nameof(configuration), "Group depth must be positive.");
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
            if (Layout is RenderLayout.Grouped grouped)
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
            else if (!started && (comparison || Layout is not RenderLayout.Tree)) Header();
            if (Layout is RenderLayout.Tree or RenderLayout.Flat { UseFullPath: false }) skip = entry.Depth;
            string name = writer.Escape(pathOverride ?? paths.Path(entry, skip));
            if (Layout is RenderLayout.Tree && comparison && entry.Depth > 1 && pathOverride is null)
                return writer.Indent(name, entry.Depth - 1);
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
            var label = cell.Kind switch
            {
                RenderCellKind.Null => Labels.Null,
                RenderCellKind.EmptyString => Labels.EmptyString,
                RenderCellKind.Group => Labels.Group,
                RenderCellKind.EmptyGroup => Labels.EmptyGroup,
                RenderCellKind.Missing => Labels.Missing,
                RenderCellKind.NotProjected => Labels.NotProjected,
                _ => throw new InvalidOperationException("Unknown render state.")
            };
            var state = writer.State(label);
            return text.Length == 0 ? state : $"{text} ({state})";
        }
    }
}

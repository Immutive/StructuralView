using Immutive.StructuralView;
using OrderExample;

internal static partial class DisplayTree
{
    private static void CheckPermutations()
    {
        var line = StructureSchema.Define<Line>("line", b =>
            b.Scalar(nameof(Line.UnitPrice), l => l.UnitPrice, _ => "単価"));
        var manual = StructureSchema.Define<Order>("orders", b =>
            b.Repeat(nameof(Order.Lines), o => o.Lines, l => l.Id, line, label: _ => "明細"));
        CheckMatching(Order.StructureSchema);
        CheckMatching(manual);
        CheckMatching(StructureSchema.From<Order>("orders"));
        UseCase.Verified(43);
    }

    private static int CheckOrder(StructureDisplayComparison screen, int[] before, int[] after)
    {
        int count = 0;
        foreach (var priority in Enum.GetValues<StructureComparisonOrder>())
        {
            var primary = priority == StructureComparisonOrder.Before ? before : after;
            var secondary = priority == StructureComparisonOrder.Before ? after : before;
            // 非優先側だけの明細を、同じ側の次の共通キーの直前に置く。なければ末尾に置く。
            // Place each unmatched line before the next common key on its side, or at the end if none follows.
            var extras = secondary.Except(primary).ToLookup(id =>
                secondary.SkipWhile(key => key != id).FirstOrDefault(primary.Contains));
            var expected = primary.SelectMany(key => extras[key].Append(key)).Concat(extras[0]);
            var actual = screen.EnumeratePairs(priority).Select(pair => pair.Before ?? pair.After!)
                .Where(node => node.Depth == 2 && node.SourceIndex.HasValue)
                .Select(node => (int)node.GetSourcePath()[1].Key!);
            Check(actual.SequenceEqual(expected));
            count++;
        }
        return count;
    }

    private static int CheckVisibility(StructureComparison comparison, StructureStyle style, int[] before, int[] after)
    {
        if (!before.SequenceEqual([1, 2, 3]) || after.Length != 3 || before.SequenceEqual(after)) return 0;
        var change = comparison.Changes.Single();
        Check(change.Kind == StructureChangeKind.Reordered);
        int count = 0;
        foreach (bool differencesOnly in new[] { true, false })
        for (int left = 0; left < 8; left++)
        for (int right = 0; right < 8; right++)
        {
            StructureStyle Screen(int mask) => style with
            {
                DifferencesOnly = differencesOnly,
                HiddenPaths = before.Except(Shown(before, mask)).Select(id =>
                    StructurePath.Root.AppendMember(nameof(Order.Lines)).AppendKey(id)).ToArray()
            };

            var projected = comparison.ForDisplay(Screen(left), Screen(right));
            foreach (var priority in Enum.GetValues<StructureComparisonOrder>())
            {
                var pairs = projected.EnumeratePairs(priority).ToArray();
                var primary = priority == StructureComparisonOrder.Before ? projected.Before : projected.After;
                Check(pairs.Select(p => priority == StructureComparisonOrder.Before ? p.Before : p.After)
                    .Where(n => n != null).SequenceEqual(primary.EnumerateNodes()));
                foreach (var (oldNode, newNode) in pairs)
                {
                    if (oldNode != null) Check(ReferenceEquals(projected.GetCounterpart(oldNode), newNode));
                    if (newNode != null) Check(ReferenceEquals(projected.GetCounterpart(newNode), oldNode));
                }
            }
            int common = left & right;
            var expected = Shown(before, common).SequenceEqual(Shown(after, common))
                ? StructureChangeVisibility.Hidden
                : common == 7 ? StructureChangeVisibility.Visible : StructureChangeVisibility.PartiallyVisible;
            var current = projected.Changes.Single();
            if (current.Change != change || current.Visibility != expected ||
                !Keys(projected.Before).SequenceEqual(Shown(before, left)) ||
                !Keys(projected.After).SequenceEqual(Shown(after, right)))
                throw new InvalidOperationException(
                    $"順序 123 → {string.Concat(after)}、表示 {left}/{right}、差分のみ {differencesOnly}。期待 {expected}、実際 {current.Visibility}");
            count++;
        }
        return count;

        static IEnumerable<int> Shown(int[] ids, int mask) => ids.Where(id => (mask & (1 << (id - 1))) != 0);
        static IEnumerable<int> Keys(StructureDisplayTree tree) => tree.EnumerateNodes()
            .Where(node => node.Depth == 2 && node.SourceIndex.HasValue)
            .Select(node => (int)node.GetSourcePath()[1].Key!);
    }
}

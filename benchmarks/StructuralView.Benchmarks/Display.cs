using Immutive.StructuralView;

internal static class Display
{
    internal static void Measure(Measurements run, Input sparse)
    {
        int size = sparse.Before.Items.Count;
        var all = new Input(size, Pattern.All, keyed: true);
        var calls = new Counters();
        var schema = calls.Define(keyed: true, selected: true);
        var style = new StructureStyle { UICulture = new("ja-JP"), Culture = new("de-DE") };
        Compare("Sparse", sparse.Before, sparse.After, sparse.Expected.Count, sparse.Expected.Count);
        Compare("All", all.Before, all.After, size, size);
        Compare("Added", new([]), all.After, 0, size);
        Compare("Removed", all.Before, new([]), size, 0);

        void Compare(string pattern, Order before, Order after, int left, int right)
        {
            var comparison = schema.Compare(before, after);
            int changes = comparison.Changes.Count();
            var display = comparison.ForDisplay(style);
            if (changes != Math.Max(left, right) || changes != display.ChangeCount ||
                display.Before.Values.Count() != left || display.After.Values.Count() != right)
                throw new InvalidOperationException($"{pattern} の変更件数または表示項目数が不正です。");

            // 初回表示で追加・削除された明細の値まで取得済み。以後は表示用の変換だけを測る。
            calls.Reset();
            long retained = Measurements.Retained(() => comparison.ForDisplay(style));
            run.Pair($"key/price/{pattern}/ja-JP/de-DE", "display", () => Read(comparison.ForDisplay(style)),
                32768 + 4096 * (left + right), "display-reuse", () => Read(display), 512, 1, calls, retained);
            if (calls.Prices + calls.Quantities + calls.Keys + calls.Comparisons != 0)
                throw new InvalidOperationException($"{pattern} で表示時に入力が再評価されました。");
        }
    }

    private static int Read(StructureDisplayComparison display) =>
        Read(display.Before) + Read(display.After);

    private static int Read(StructureDisplayTree tree)
    {
        int length = 0;
        foreach (var node in tree.Values) length += node.Text.Length;
        return length;
    }
}

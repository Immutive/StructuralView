using System.Globalization;
using System.Reflection;
using Immutive.StructuralView;

// ライブラリの公開 API だけを使う、依存パッケージ不要の受入テスト。
// 表示形式の細部ではなく、注文を読み、選び、比較する意味を検証する。
var failures = new List<string>();
var passed = 0;

Run("既存モデルの読み取りと比較", () =>
{
    var schema = StructureSchema.From<SimpleInvoice>("simple");
    var data = new SimpleInvoice("sample-a", 12.5);
    var values = schema.Read(data).Values.ToArray();
    Equal(2, values.Length);
    Assert(values.Any(v => Equals(v.Value, "sample-a")), "注文名を読み取ること。");
    Assert(values.Any(v => Equals(v.Value, 12.5)), "数値を元の型で読み取ること。");
    Assert(!schema.Compare(data, data with { }).HasChanges, "等しいモデルに差分を作らないこと。");
    var change = schema.Compare(data, data with { Price = 13.5 }).Changes.Single();
    Equal(StructureChangeKind.Modified, change.Kind);
    Equal(12.5, (double)change.Before!.Value!);
    Equal(13.5, (double)change.After!.Value!);
});

Run("キーに従って追加・削除・変更を分類", () =>
{
    var fixture = ItemFixture.Create("keyed");
    var selected = fixture.StructureSchema.Select(fixture.Items.All().Get(fixture.Price));
    var before = new ItemReport([new Item(1, 120, 1), new Item(2, 200, 1)]);
    var after = new ItemReport([new Item(1, 135, 1), new Item(3, 300, 1)]);
    var changes = selected.Compare(before, after).Changes.ToArray();
    Equal(3, changes.Length);
    Equal(1, changes.Count(c => c.Kind == StructureChangeKind.Added));
    Equal(1, changes.Count(c => c.Kind == StructureChangeKind.Removed));
    Equal(1, changes.Count(c => c.Kind == StructureChangeKind.Modified));
    var modified = changes.Single(c => c.Kind == StructureChangeKind.Modified);
    Equal(120d, (double)modified.Before!.Value!);
    Equal(135d, (double)modified.After!.Value!);
});

Run("同じ行の集合を並べ替えた場合は Reordered", () =>
{
    var fixture = ItemFixture.Create("reorder");
    var selected = fixture.StructureSchema.Select(fixture.Items.All().Get(fixture.Price));
    var first = new Item(1, 10, 1);
    var second = new Item(2, 20, 1);
    var changes = selected.Compare(new([first, second]), new([second, first])).Changes.ToArray();
    Equal(1, changes.Length);
    Equal(StructureChangeKind.Reordered, changes[0].Kind);
});

Run("計算結果だけを選ぶと元値の変更を数えない", () =>
{
    var fixture = ItemFixture.Create("calculation");
    var selected = fixture.StructureSchema.Select(fixture.Items.All().Get(fixture.Adjusted));
    var comparison = selected.Compare(new([new Item(7, 100, 1)]), new([new Item(7, 50, 2)]));
    Assert(!comparison.HasChanges, "100 × 1 と 50 × 2 は同じ計算結果であること。");
    Equal(100d, (double)comparison.Before.Values.Single().Value!);
    Equal(100d, (double)comparison.After.Values.Single().Value!);
});

Run("同じキーの行で元の列と動的な計算列を選ぶ", () =>
{
    var fixture = ItemFixture.Create("row-fields");
    var row = fixture.Items.ByKey(7);
    var selected = fixture.StructureSchema.Select(row.Get(fixture.Price), row.Get(fixture.Adjusted));
    var values = selected.Read(new([new Item(8, 900, 3), new Item(7, 50, 2)])).Values.ToArray();
    Equal(2, values.Length);
    Equal(50d, (double)values[0].Value!);
    Equal(100d, (double)values[1].Value!);
});

Run("定義の拡張は元の StructureSchema と既存ハンドルを保持", () =>
{
    StructureField<SimpleInvoice, double> price = null!;
    var original = StructureSchema.Define<SimpleInvoice>("extension", b =>
        price = b.Scalar("Price", x => x.Price));
    StructureField<SimpleInvoice, double> doubled = null!;
    var extended = original.Extend(b => doubled = b.Scalar("Doubled", x => x.Price * 2));
    var input = new SimpleInvoice("sample", 10);
    Equal(1, original.Read(input).Values.Count());
    Equal(2, extended.Read(input).Values.Count());
    var selected = extended.Select(price, doubled);
    SequenceEqual(new object?[] { 10d, 20d }, selected.Read(input).Values.Select(v => v.Value));
});

Run("入れ子の繰り返しを外側と内側のキーで選ぶ", () =>
{
    StructureField<Reading, double> value = null!;
    var readingSchema = StructureSchema.Define<Reading>("reading", b => value = b.Scalar("Value", r => r.Value));
    StructureRepeat<InvoiceBatch, Reading> readings = null!;
    var batchSchema = StructureSchema.Define<InvoiceBatch>("batch", b =>
        readings = b.Repeat("Readings", x => x.Readings, x => x.Id, readingSchema));
    StructureRepeat<BatchReport, InvoiceBatch> batches = null!;
    var schema = StructureSchema.Define<BatchReport>("batches", b =>
        batches = b.Repeat("Batches", x => x.Batches, x => x.Id, batchSchema));
    var selection = batches.ByKey("target").Repeat(readings).ByKey(2).Get(value);
    var selected = schema.Select(selection);
    var input = new BatchReport([
        new("other", [new(2, 999)]),
        new("target", [new(1, 100), new(2, 200)])]);
    Equal(200d, (double)selected.Read(input).Values.Single().Value!);
    var restored = schema.RestoreSelection(selected.SaveSelection());
    Equal(200d, (double)restored.Read(input).Values.Single().Value!);
});

Run("キーの比較規則を検索と左右照合で共有", () =>
{
    StructureField<NamedReading, double> value = null!;
    var readingSchema = StructureSchema.Define<NamedReading>("named-reading", b =>
        value = b.Scalar("Value", x => x.Value));
    StructureRepeat<NamedReport, NamedReading> rows = null!;
    var schema = StructureSchema.Define<NamedReport>("named-report", b =>
        rows = b.Repeat("Rows", x => x.Rows, x => x.Id, readingSchema,
            comparer: StringComparer.OrdinalIgnoreCase, policyId: "ordinal-ignore-case"));
    var selected = schema.Select(rows.ByKey("item-a").Get(value));
    var comparison = selected.Compare(new([new("ITEM-A", 10)]), new([new("Item-A", 11)]));
    var changes = comparison.Changes.ToArray();
    Equal(1, changes.Length);
    Equal(StructureChangeKind.Modified, changes[0].Kind);
    Equal(10d, (double)changes[0].Before!.Value!);
    Equal(11d, (double)changes[0].After!.Value!);
    Equal("ITEM-A", (string)comparison.Before.Values.Single().Path.Single(p => p.Kind == StructurePathSegmentKind.Key).Key!);
    Equal("Item-A", (string)comparison.After.Values.Single().Path.Single(p => p.Kind == StructurePathSegmentKind.Key).Key!);
    Equal("ITEM-A", (string)changes[0].Before!.Path.Single(p => p.Kind == StructurePathSegmentKind.Key).Key!);
    Equal("Item-A", (string)changes[0].After!.Path.Single(p => p.Kind == StructurePathSegmentKind.Key).Key!);
});

Run("取得し直した反復ハンドルでも動的な計算列を参照", () =>
{
    var fixture = ItemFixture.Create("rediscovered");
    var rows = fixture.StructureSchema.GetRepeat<Item>("Items");
    var computed = rows.Element.GetField<double>("Adjusted");
    var selected = fixture.StructureSchema.Select(rows.ByKey(7).Get(computed));
    Equal(100d, (double)selected.Read(new([new Item(7, 50, 2)])).Values.Single().Value!);
    var originalHandle = fixture.StructureSchema.Select(rows.ByKey(7).Get(fixture.Adjusted));
    Equal(100d, (double)originalHandle.Read(new([new Item(7, 50, 2)])).Values.Single().Value!);
});

Run("null の値・存在しない行・null の祖先を区別", () =>
{
    StructureField<NullableReading, string?> value = null!;
    var rowSchema = StructureSchema.Define<NullableReading>("nullable-reading", b =>
        value = b.Scalar("Text", x => x.Text));
    StructureRepeat<NullableReport, NullableReading> rows = null!;
    var schema = StructureSchema.Define<NullableReport>("nullable-report", b =>
        rows = b.Repeat("Rows", x => x.Rows, x => x.Id, rowSchema));
    var selected = schema.Select(rows.ByKey(1).Get(value));
    var present = selected.Read(new([new(1, null)])).Values.Single();
    Equal(StructureValueStatus.Present, present.Status);
    Assert(present.Value is null, "到達した値が null でも Present であること。");
    Equal(typeof(string), present.ValueType);
    Equal(StructureValueStatus.Missing, selected.Read(new([])).Values.Single().Status);
    Equal(StructureValueStatus.NullAncestor, selected.Read(new(null)).Values.Single().Status);
    Equal(0, schema.Select(rows.All().Get(value)).Read(new([])).Values.Count());
});

Run("グループの null 祖先を値の null と区別", () =>
{
    StructureField<OptionalMetadata, string?> note = null!;
    var metadata = StructureSchema.Define<OptionalMetadata>("metadata", b => note = b.Scalar("Note", x => x.Note));
    StructureGroup<MetadataReport, OptionalMetadata> group = null!;
    var schema = StructureSchema.Define<MetadataReport>("metadata-report", b =>
        group = b.Group("Metadata", x => x.Metadata!, metadata));
    var selected = schema.Select(group.Get(note));
    Equal(StructureValueStatus.NullAncestor, selected.Read(new(null)).Values.Single().Status);
    Equal(StructureValueStatus.Present, selected.Read(new(new(null))).Values.Single().Status);
});

Run("翻訳と丸めを変えても元の差分を保持", () =>
{
    StructureField<SimpleInvoice, double> price = null!;
    var schema = StructureSchema.Define<SimpleInvoice>("localized", b =>
        price = b.Scalar("Price", x => x.Price, culture =>
            culture.TwoLetterISOLanguageName == "ja" ? "単価" : "Price"));
    var comparison = schema.Select(price).Compare(new("s", 10.1), new("s", 10.2));
    var japanese = new StructureStyle
    {
        Culture = CultureInfo.InvariantCulture,
        UICulture = CultureInfo.GetCultureInfo("ja-JP"),
        NumberFormat = "F0"
    };
    var english = new StructureStyle
    {
        Culture = CultureInfo.GetCultureInfo("en-US"),
        UICulture = CultureInfo.GetCultureInfo("en-US"),
        NumberFormat = "F2"
    };
    var markdown = comparison.RenderMarkdown(japanese);
    Assert(markdown.Contains("単価", StringComparison.Ordinal), "UICulture で項目名を翻訳すること。");
    Assert(markdown.Contains("表示値一致", StringComparison.Ordinal), "丸め後の表示が一致しても変更を隠さないこと。");
    Assert(comparison.RenderHtml(english).Contains("10.20", StringComparison.Ordinal), "同じ結果を別の精度で出力できること。");
    Equal(1, comparison.Changes.Count());
    Equal(StructureChangeKind.Modified, comparison.Changes.Single().Kind);
    Equal(10.1, (double)comparison.Before.Values.Single().Value!);
    Equal(10.2, (double)comparison.After.Values.Single().Value!);
});

Run("HTML 出力は値をエスケープ", () =>
{
    var schema = StructureSchema.From<SimpleInvoice>("html");
    var html = schema.Read(new("<script>alert('x')</script>", 1)).RenderHtml();
    Assert(html.Contains("&lt;script&gt;", StringComparison.Ordinal), "文字列値を HTML として解釈しないこと。");
    Assert(!html.Contains("<script>", StringComparison.Ordinal), "実行可能な要素を生成しないこと。");
});

Run("比較対象の選択と比較後の非表示を区別", () =>
{
    StructureField<TwoValues, double> visible = null!;
    var schema = StructureSchema.Define<TwoValues>("display-boundary", b =>
    {
        visible = b.Scalar("Visible", x => x.Visible);
        b.Scalar("Rate", x => x.Hidden);
    });
    var before = new TwoValues(10, 20);
    var after = new TwoValues(11, 21);
    var comparison = schema.Compare(before, after);
    var hidden = comparison.Changes.Single(c => Equals(c.Before?.Value, 20d));
    var markdown = comparison.RenderMarkdown(new StructureStyle { HiddenPaths = [hidden.Path] });
    Assert(markdown.Contains("Visible", StringComparison.Ordinal), "表示対象の行が残ること。");
    Assert(!markdown.Contains("Rate", StringComparison.Ordinal), "隠した項目名を出力しないこと。");
    Equal(2, comparison.Changes.Count());
    Equal(2, comparison.After.Values.Count());
    Equal(1, schema.Select(visible).Compare(before, after).Changes.Count());
});

Run("同じ読み取り結果を繰り返し使っても getter は一度", () =>
{
    StructureField<CountingInput, double> value = null!;
    var schema = StructureSchema.Define<CountingInput>("memoized-read", b => value = b.Scalar("Value", x => x.ReadValue()));
    var input = new CountingInput(42);
    var result = schema.Select(value).Read(input);
    Equal(42d, (double)result.Values.Single().Value!);
    Equal(42d, (double)result.Values.Single().Value!);
    _ = result.Root.Children.ToArray();
    _ = result.RenderMarkdown();
    _ = result.RenderHtml();
    Equal(1, input.ReadCount);
});

Run("全体の値・表示を先に使ってもRootと評価済みの値・例外を共有", () =>
{
    var schema = StructureSchema.Define<CountingInput>("deferred-public-root", b =>
        b.Scalar("Value", x => x.ReadValue()));
    var input = new CountingInput(42);
    var result = schema.Read(input);
    Equal(0, input.ReadCount);
    Equal(42d, (double)result.Values.Single().Value!);
    Assert(result.RenderMarkdown().Contains("42", StringComparison.Ordinal), "Root取得前にも表示できること。");
    Assert(result.RenderHtml().Contains("42", StringComparison.Ordinal), "同じ内部評価からHTMLを表示できること。");

    var roots = new StructureNode[16];
    Parallel.For(0, roots.Length, index =>
    {
        roots[index] = result.Root;
        Equal(42d, (double)roots[index].Children.Single().Value!);
    });
    Assert(roots.All(node => ReferenceEquals(roots[0], node)), "並行した初回取得でも公開Rootを共有すること。");
    Assert(result.Root.Path.IsRoot, "公開Rootの位置を維持すること。");
    Equal("Value", result.Root.Children.Single().Path.Single().MemberId);
    Equal(42d, (double)result.Values.Single().Value!);
    Equal(1, input.ReadCount);

    var reads = 0;
    var failure = new InvalidOperationException("shared-getter-failure");
    var failing = StructureSchema.Define<CountingInput>("deferred-public-root-failure", b =>
        b.Scalar<double>("Value", _ => { reads++; throw failure; })).Read(input);
    Equal(0, reads);
    SameFailure(() => failing.Values.ToArray());
    SameFailure(() => failing.RenderMarkdown());
    SameFailure(() => _ = failing.Root.Children.Single().Value);
    SameFailure(() => failing.RenderHtml());
    Equal(1, reads);

    void SameFailure(Action action)
    {
        try { action(); }
        catch (InvalidOperationException actual)
        {
            Assert(ReferenceEquals(failure, actual), "値・表示・Rootで同じGetter例外を再利用すること。");
            return;
        }
        throw new InvalidOperationException("Expected the cached getter failure.");
    }
});

Run("比較結果と左右の値・帳票は同じ評価を再利用", () =>
{
    var schema = StructureSchema.Define<CountingInput>("memoized-compare", b => b.Scalar("Value", x => x.ReadValue()));
    var before = new CountingInput(1);
    var after = new CountingInput(2);
    var comparison = schema.Compare(before, after);
    Assert(comparison.HasChanges, "値が異なること。");
    Equal(1, comparison.Changes.Count());
    Equal(1d, (double)comparison.Before.Values.Single().Value!);
    Equal(2d, (double)comparison.After.Values.Single().Value!);
    _ = comparison.RenderMarkdown();
    _ = comparison.RenderHtml();
    _ = comparison.Changes.ToArray();
    Equal(1, before.ReadCount);
    Equal(1, after.ReadCount);
});

Run("差分の公開ラッパーは並行取得でも同じ値・実キー・インスタンスを保持", () =>
{
    var element = StructureSchema.Define<NamedReading>("lazy-side-element", b => b.Scalar("Value", x => x.Value));
    var schema = StructureSchema.Define<NamedReport>("lazy-side", b =>
        b.Repeat("Rows", x => x.Rows, x => x.Id, element, StringComparer.OrdinalIgnoreCase));
    var comparison = schema.Compare(new([new("a", 1), new("b", 2)]), new([new("B", 20), new("A", 10)]));
    Assert(comparison.HasChanges, "変更を短絡検出すること。");
    var changes = comparison.Changes.ToArray();
    Equal(3, changes.Length);
    var beforeResults = new StructureTree[16];
    var afterResults = new StructureTree[16];
    var snapshots = new (StructurePath Path, StructureNode? Before, StructureNode? After,
        IReadOnlyList<object?> BeforeOrder, IReadOnlyList<object?> AfterOrder)[16, changes.Length];
    Parallel.For(0, 16, i =>
    {
        beforeResults[i] = comparison.Before;
        afterResults[i] = comparison.After;
        for (var j = 0; j < changes.Length; j++)
        {
            var change = changes[j];
            snapshots[i, j] = (change.Path, change.Before, change.After, change.BeforeOrder, change.AfterOrder);
        }
    });
    for (var i = 0; i < 16; i++)
    {
        Assert(ReferenceEquals(beforeResults[0], beforeResults[i]), "Before結果を共有すること。");
        Assert(ReferenceEquals(afterResults[0], afterResults[i]), "After結果を共有すること。");
        for (var j = 0; j < changes.Length; j++)
        {
            var first = snapshots[0, j]; var actual = snapshots[i, j];
            Assert(ReferenceEquals(first.Path, actual.Path) && ReferenceEquals(first.Before, actual.Before) &&
                ReferenceEquals(first.After, actual.After) && ReferenceEquals(first.BeforeOrder, actual.BeforeOrder) &&
                ReferenceEquals(first.AfterOrder, actual.AfterOrder), "同じ差分の公開オブジェクトを共有すること。");
        }
    }
    var modified = changes.Single(c => Equals(c.Before?.Value, 1d));
    Equal("a", modified.Before!.Path.Single(s => s.Kind == StructurePathSegmentKind.Key).Key);
    Equal("A", modified.After!.Path.Single(s => s.Kind == StructurePathSegmentKind.Key).Key);
    Equal(10d, modified.After.Value);
    var reorder = changes.Single(c => c.Kind == StructureChangeKind.Reordered);
    SequenceEqual(new object?[] { "a", "b" }, reorder.BeforeOrder);
    SequenceEqual(new object?[] { "B", "A" }, reorder.AfterOrder);
    Assert(comparison.Changes.Zip(changes).All(pair => ReferenceEquals(pair.First, pair.Second)), "再列挙でも変更を共有すること。");
});

Run("選択設定の保存復元は選択順とキーを維持", () =>
{
    var fixture = ItemFixture.Create("saved-selection");
    var row = fixture.Items.ByKey(7);
    var selected = fixture.StructureSchema.Select(row.Get(fixture.Adjusted), row.Get(fixture.Price));
    var saved = selected.SaveSelection();
    Assert(!string.IsNullOrWhiteSpace(saved), "保存結果が空でないこと。");
    var restored = fixture.StructureSchema.RestoreSelection(saved);
    var values = restored.Read(new([new Item(3, 700, 3), new Item(7, 50, 2)])).Values;
    SequenceEqual(new object?[] { 100d, 50d }, values.Select(v => v.Value));
    var foreign = ItemFixture.Create("different-schema");
    Throws<ArgumentException>(() => foreign.StructureSchema.RestoreSelection(saved));
});

Run("条件を跨ぐ行を追加ではなく元キーの変更として比較", () =>
{
    var fixture = ItemFixture.Create("threshold");
    var selected = fixture.StructureSchema.Select(fixture.Items.Where(fixture.Price, x => x >= 900).Get(fixture.Price));
    var changes = selected.Compare(new([new Item(1, 800, 1)]), new([new Item(1, 950, 1)])).Changes.ToArray();
    Equal(1, changes.Length);
    Equal(StructureChangeKind.Modified, changes[0].Kind);
    Equal(800d, (double)changes[0].Before!.Value!);
    Equal(950d, (double)changes[0].After!.Value!);
    Throws<NotSupportedException>(() => selected.SaveSelection());
});

Run("別の定義のフィールドと誤った型を早期拒否", () =>
{
    var fixture = ItemFixture.Create("scope-owner");
    StructureField<Item, double> foreignPrice = null!;
    _ = StructureSchema.Define<Item>("foreign-item", b => foreignPrice = b.Scalar("Price", x => x.Price));
    Throws<ArgumentException>(() => fixture.Items.ByKey(7).Get(foreignPrice));
    var reflection = StructureSchema.From<SimpleInvoice>("typed-lookup");
    Throws<ArgumentException>(() => reflection.GetField<string>("Price"));
    Throws<ArgumentException>(() => reflection.GetField<double>("Unknown"));
    Throws<ArgumentException>(() => fixture.StructureSchema.Select(fixture.Items.ByKey("wrong-key-type").Get(fixture.Price)));
    var groups = StructureSchema.From<MetadataReport>("typed-group");
    Throws<ArgumentException>(() => groups.GetGroup<OtherMetadata>("Metadata"));
    var firstGroup = groups.GetGroup<OptionalMetadata>("Metadata");
    var secondGroup = groups.GetGroup<OptionalMetadata>("Metadata");
    var note = firstGroup.Definition.GetField<string?>("Note");
    Equal("note", (string)groups.Select(secondGroup.Get(note)).Read(new(new("note"))).Values.Single().Value!);
});

Run("重複したキーで行の対応を曖昧にしない", () =>
{
    var fixture = ItemFixture.Create("duplicate-key");
    var selected = fixture.StructureSchema.Select(fixture.Items.All().Get(fixture.Price));
    Throws<ArgumentException>(() => selected.Read(new([new Item(1, 10, 1), new Item(1, 20, 1)])).Values.ToArray());
});

Run("公開型と公開署名に内部エンジンを露出しない", () =>
{
    var exported = typeof(StructureSchema).Assembly.GetExportedTypes();
    Assert(exported.Length > 0, "公開 API が存在すること。");
    foreach (var type in exported)
    {
        Assert(type.Namespace == "Immutive.StructuralView", $"想定外の公開名前空間です。{type}");
        CheckPublicType(type);
        foreach (var constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            foreach (var parameter in constructor.GetParameters()) CheckPublicType(parameter.ParameterType);
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            CheckPublicType(method.ReturnType);
            foreach (var parameter in method.GetParameters()) CheckPublicType(parameter.ParameterType);
        }
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            CheckPublicType(property.PropertyType);
    }
});

Console.WriteLine($"受入テスト: {passed} 件成功、{failures.Count} 件失敗");
if (failures.Count > 0)
{
    foreach (var failure in failures) Console.Error.WriteLine(failure);
    return 1;
}
return 0;

void Run(string name, Action action)
{
    try
    {
        action();
        passed++;
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures.Add($"FAIL {name}: {error}");
        Console.WriteLine($"FAIL {name}: {error.Message}");
    }
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected: {expected}; actual: {actual}");
}

static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual)
{
    if (!expected.SequenceEqual(actual)) throw new InvalidOperationException("値または順序が一致しません。");
}

static void Throws<TException>(Action action) where TException : Exception
{
    try { action(); }
    catch (TException) { return; }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static void CheckPublicType(Type type)
{
    Assert(type.Namespace is null || !type.Namespace.StartsWith("Immutive.StructuralView.Engine", StringComparison.Ordinal),
        $"内部エンジンが公開されています: {type}");
    if (type.HasElementType) CheckPublicType(type.GetElementType()!);
    if (type.IsGenericType)
        foreach (var argument in type.GetGenericArguments()) CheckPublicType(argument);
}

sealed record SimpleInvoice(string Name, double Price);
sealed record TwoValues(double Visible, double Hidden);
sealed record Item(int Id, double Price, double Factor);
sealed record ItemReport(IReadOnlyList<Item>? Items);
sealed record Reading(int Id, double Value);
sealed record InvoiceBatch(string Id, IReadOnlyList<Reading> Readings);
sealed record BatchReport(IReadOnlyList<InvoiceBatch> Batches);
sealed record NamedReading(string Id, double Value);
sealed record NamedReport(IReadOnlyList<NamedReading> Rows);
sealed record NullableReading(int Id, string? Text);
sealed record NullableReport(IReadOnlyList<NullableReading>? Rows);
sealed record OptionalMetadata(string? Note);
sealed record OtherMetadata(string? Note);
sealed record MetadataReport(OptionalMetadata? Metadata);

sealed class CountingInput(double value)
{
    public int ReadCount { get; private set; }
    public double ReadValue()
    {
        ReadCount++;
        return value;
    }
}

sealed record ItemFixture(StructureSchema<ItemReport> StructureSchema, StructureRepeat<ItemReport, Item> Items,
    StructureField<Item, double> Price, StructureField<Item, double> Adjusted)
{
    public static ItemFixture Create(string id)
    {
        StructureField<Item, double> price = null!;
        StructureField<Item, double> adjusted = null!;
        var element = Immutive.StructuralView.StructureSchema.Define<Item>(id + "/item", b =>
        {
            b.Scalar("Id", x => x.Id);
            price = b.Scalar("Price", x => x.Price);
            b.Scalar("Factor", x => x.Factor);
            adjusted = b.Scalar("Adjusted", x => x.Price * x.Factor);
        });
        StructureRepeat<ItemReport, Item> rows = null!;
        var schema = Immutive.StructuralView.StructureSchema.Define<ItemReport>(id, b =>
            rows = b.Repeat("Items", x => x.Items, x => x.Id, element));
        return new(schema, rows, price, adjusted);
    }
}

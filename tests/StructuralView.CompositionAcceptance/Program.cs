using Consumer;
using Immutive.StructuralView;

var tests = new (string Name, Action Run)[]
{
    ("ルートへの追加は定義関数を一回だけ呼び、元のスキーマを保持", () =>
    {
        var original = StructureSchema.Define<Item>("root", b => b.Scalar("Price", p => p.Price));
        StructureField<Item, double> adjusted = null!;
        var calls = 0;
        var extended = original.Extend("calculation", b => { calls++; adjusted = b.Scalar("Adjusted", p => p.Price * p.Factor); });
        Equal(1, calls);
        Values(original.Read(new(7, 50, 2)), 50d);
        Values(extended.Select(adjusted).Read(new(7, 50, 2)), 100d);
        Throws<ArgumentException>(() => original.Select(adjusted));
        Equal(1, calls);
    }),
    ("共有した要素定義のうち指定した配置だけへ追加", () =>
    {
        StructureField<Item, double> price = null!;
        var item = StructureSchema.Define<Item>("item", b => price = b.Scalar("Price", p => p.Price));
        StructureRepeat<Report, Item> left = null!, right = null!;
        var schema = StructureSchema.Define<Report>("report", b =>
        {
            left = b.Repeat("Left", p => p.Left, p => p.Id, item);
            right = b.Repeat("Right", p => p.Right, p => p.Id, item);
        });
        StructureField<Item, double> adjusted = null!;
        var extended = schema.Extend(left, "adjusted", b => adjusted = b.Scalar("Adjusted", p => p.Price * p.Factor));
        var input = new Report([new(7, 50, 2)], [new(7, 30, 3)]);
        Values(extended.Select(left.ByKey(7).Get(price), left.ByKey(7).Get(adjusted), right.ByKey(7).Get(price)).Read(input), 50d, 100d, 30d);
        Throws<ArgumentException>(() => extended.Select(right.ByKey(7).Get(adjusted)));
        Values(schema.Read(input), 50d, 30d);
        var found = extended.GetRepeat<Item>("Left");
        Values(extended.Select(found.ByKey(7).Get(found.Element.GetField<double>("Adjusted"))).Read(input), 100d);
    }),
    ("繰り返し追加後も選択保存と左右比較を維持", () =>
    {
        StructureField<Item, double> price = null!;
        var item = StructureSchema.Define<Item>("item", b => price = b.Scalar("Price", p => p.Price));
        StructureRepeat<Report, Item> rows = null!;
        var schema = StructureSchema.Define<Report>("report", b => rows = b.Repeat("Left", p => p.Left, p => p.Id, item));
        StructureField<Item, double> computed = null!;
        var extended = schema.Extend(rows, "calculated", b => computed = b.Scalar("Adjusted", p => p.Price * p.Factor));
        var selected = extended.Select(rows.ByKey(7).Get(price), rows.ByKey(7).Get(computed));
        var restored = extended.RestoreSelection(selected.SaveSelection());
        Equal(1, restored.Compare(new([new(7, 100, 1)], []), new([new(7, 50, 2)], [])).Changes.Count());
        Values(restored.Read(new([new(7, 50, 2)], [])), 50d, 100d);
    }),
    ("nullグループでは追加Getterを評価しない", () =>
    {
        var item = StructureSchema.Define<Item?>("optional-item", b => b.Scalar("Price", p => p!.Price));
        StructureGroup<Container, Item?> group = null!;
        var original = StructureSchema.Define<Container>("container", b => group = b.Group("Item", p => p.Item, item));
        var calls = 0;
        StructureField<Container, double> computed = null!;
        var extended = original.Extend(group, "calculated", b => computed = b.Scalar("Adjusted", p => { calls++; return p.Item!.Price * p.Item.Factor; }));
        var missing = extended.Select(computed).Read(new(null)).Values.Single();
        Equal(StructureValueStatus.NullAncestor, missing.Status);
        Equal(0, calls);
        Values(extended.Select(computed).Read(new(new(7, 50, 2))), 100d);
        Equal(1, calls);
        Equal(1, extended.Compare(new(new(7, 50, 2)), new(new(7, 50, 3))).Changes.Count());
    }),
    ("選択していない追加GetterとMapperは呼ばない", () =>
    {
        StructureField<Item, double> price = null!;
        var original = StructureSchema.Define<Item>("item", b => price = b.Scalar("Price", p => p.Price));
        var extended = original.Extend("bad", b => b.Scalar<int>("Unused", _ => throw new InvalidOperationException("must stay lazy")));
        Values(extended.Select(price).Read(new(7, 50, 2)), 50d);
    }),
    ("入力変換は遅延し同じ結果の各出力で共有", () =>
    {
        var schema = StructureSchema.Define<Item>("item", b => b.Scalar("Price", p => p.Price));
        var calls = 0;
        var mapped = schema.MapSource<Container>(value => { calls++; return value.Item!; });
        var result = mapped.Read(new(new(7, 50, 2)));
        Equal(0, calls);
        Values(result, 50d);
        _ = result.RenderHtml(); _ = result.RenderMarkdown();
        Equal(1, calls);
        Equal(1, mapped.Compare(new(new(7, 50, 2)), new(new(7, 51, 2))).Changes.Count());
        Equal(3, calls);
    }),
    ("入れ子は外側Allで各内側行へ追加", () =>
    {
        var item = StructureSchema.Define<Item>("item", b => b.Scalar("Price", p => p.Price));
        StructureRepeat<Report, Item> inner = null!;
        var report = StructureSchema.Define<Report>("report", b => inner = b.Repeat("Left", p => p.Left, p => p.Id, item));
        StructureRepeat<Batch, Report> outer = null!;
        var schema = StructureSchema.Define<Batch>("batch", b => outer = b.Repeat("Reports", p => p.Reports, report));
        StructureField<Item, double> computed = null!;
        var nested = outer.All().Repeat(inner);
        var extended = schema.Extend(nested, "calculation", b => computed = b.Scalar("Adjusted", p => p.Price * p.Factor));
        Values(extended.Select(nested.ByKey(7).Get(computed)).Read(new([new([new(7, 50, 2)], []), new([new(7, 30, 3)], [])])), 100d, 90d);
        Throws<ArgumentException>(() => schema.Extend(outer.ByIndex(0).Repeat(inner), "invalid", b => b.Scalar("New", p => p.Price)));
    }),
    ("同じ配置の重複名と異なる定義の配置を拒否", () =>
    {
        var schema = StructureSchema.Define<Item>("item", b => b.Scalar("Price", p => p.Price));
        Throws<ArgumentException>(() => schema.Extend("same", b => b.Scalar("Price", p => p.Factor)));
        StructureRepeat<Report, Item> other = null!;
        _ = StructureSchema.Define<Report>("other", b => other = b.Repeat("Left", p => p.Left, schema));
        var host = StructureSchema.Define<Report>("host", b => b.Repeat("Left", p => p.Left, schema));
        Throws<ArgumentException>(() => host.Extend(other, "bad", b => b.Scalar("Extra", p => p.Price)));
    }),
    ("派生スキーマの再利用で追加や入力変換を黙って失わない", () =>
    {
        var schema = StructureSchema.Define<Item>("item", b => b.Scalar("Price", p => p.Price));
        var extended = schema.Extend("calculation", b => b.Scalar("Adjusted", p => p.Price * p.Factor));
        var mapped = schema.MapSource<Container>(p => p.Item!);
        Throws<NotSupportedException>(() => StructureSchema.Define<Report>("host", b => b.Repeat("Left", p => p.Left, extended)));
        Throws<NotSupportedException>(() => mapped.Extend(b => b.Scalar("Extra", p => p.Item!.Price)));
        Values(extended.Read(new(7, 50, 2)), 50d, 100d);
    }),
    ("追加ハンドルを同名同型の項目がある別配置で使えない", () =>
    {
        var item = StructureSchema.Define<Item>("shared-item", b => b.Scalar("Price", p => p.Price));
        var rightDefinition = item.Extend(b => b.Scalar("Adjusted", _ => 900d));
        StructureRepeat<Report, Item> left = null!, right = null!;
        var schema = StructureSchema.Define<Report>("separate-placements", b =>
        {
            left = b.Repeat("Left", p => p.Left, p => p.Id, item);
            right = b.Repeat("Right", p => p.Right, p => p.Id, rightDefinition);
        });
        StructureField<Item, double> computed = null!;
        var extended = schema.Extend(left, "calculation", b => computed = b.Scalar("Adjusted", p => p.Price * p.Factor));
        var input = new Report([new(7, 50, 2)], [new(7, 30, 3)]);
        Values(extended.Select(left.ByKey(7).Get(computed)).Read(input), 100d);
        Throws<ArgumentException>(() => extended.Select(right.ByKey(7).Get(computed)));
        Values(extended.Select(right.ByKey(7).Get(rightDefinition.GetField<double>("Adjusted"))).Read(input), 900d);
    }),
    ("別の派生枝で追加した同名同型のハンドルを拒否", () =>
    {
        var schema = StructureSchema.Define<Item>("branches", b => b.Scalar("Price", p => p.Price));
        StructureField<Item, double> first = null!;
        var left = schema.Extend("first-calculation", b => first = b.Scalar("Adjusted", _ => 100d));
        var right = schema.Extend("second-calculation", b => b.Scalar("Adjusted", _ => 200d));
        Values(left.Select(first).Read(new(7, 50, 2)), 100d);
        Throws<ArgumentException>(() => right.Select(first));
        StructureField<Item, double> auto = null!;
        _ = schema.Extend(b => auto = b.Scalar("Auto", _ => 300d));
        var otherAuto = schema.Extend(b => b.Scalar("Auto", _ => 400d));
        Throws<ArgumentException>(() => otherAuto.Select(auto));
    }),
    ("グループへ追加した子グループを再探索して計算項目を使える", () =>
    {
        var item = StructureSchema.Define<Item>("group-base", b => b.Scalar("Price", p => p.Price));
        StructureGroup<Container, Item> group = null!;
        var schema = StructureSchema.Define<Container>("added-group", b => group = b.Group("Item", p => p.Item!, item));
        var child = StructureSchema.Define<Item>("group-calculation", b => b.Scalar("Calculated", p => p.Price * p.Factor));
        var callbacks = 0;
        var extended = schema.Extend(group, "nested-group", b =>
        {
            callbacks++;
            b.Group("Nested", p => p.Item!, child);
        });
        var found = extended.GetGroup<Item>("Item", "Nested");
        var field = found.Definition.GetField<double>("Calculated");
        Values(extended.Select(found.Get(field)).Read(new(new(7, 50, 2))), 100d);
        Throws<ArgumentException>(() => extended.GetGroup<Container>("Item", "Nested"));
        Throws<ArgumentException>(() => schema.GetGroup<Item>("Item", "Nested"));
        Equal(1, callbacks);
    }),
    ("グループへ追加した繰り返しを再探索して明示要素定義を保持", () =>
    {
        var item = StructureSchema.Define<Item>("repeat-base", b => b.Scalar("Price", p => p.Price));
        StructureGroup<Container, Item> group = null!;
        var schema = StructureSchema.Define<Container>("added-repeat", b => group = b.Group("Item", p => p.Item!, item));
        var child = StructureSchema.Define<Item>("repeat-calculation", b => b.Scalar("Calculated", p => p.Price * p.Factor));
        var extended = schema.Extend(group, "nested-repeat", b =>
            b.Repeat("NestedRows", p => new[] { p.Item! }, p => p.Id, child));
        var found = extended.GetRepeat<Item>("Item", "NestedRows");
        var field = found.Element.GetField<double>("Calculated");
        var selected = extended.Select(found.ByKey(7).Get(field));
        Values(selected.Read(new(new(7, 50, 2))), 100d);
        Values(extended.RestoreSelection(selected.SaveSelection()).Read(new(new(7, 50, 2))), 100d);
        Equal(StructureValueStatus.NullAncestor, selected.Read(new(null)).Values.Single().Status);
    }),
    ("row.Getはleafが共通でも別枝の親宣言を拒否", () =>
    {
        var item = StructureSchema.Define<Item>("shared-leaf", b => b.Scalar("Price", p => p.Price));
        var source = StructureSchema.Define<Report>("parent-branches", _ => { });
        var left = source.Extend(b => b.Group("Choice", p => p.Left[0], item));
        var right = source.Extend(b => b.Group("Choice", p => p.Right[0], item));
        StructureRepeat<Batch, Report> rows = null!;
        var schema = StructureSchema.Define<Batch>("host", b => rows = b.Repeat("Reports", p => p.Reports, left));
        var input = new Batch([new([new(1, 10, 1)], [new(2, 20, 1)])]);
        Values(schema.Select(rows.ByIndex(0).Get(left.GetField<double>("Choice", "Price"))).Read(input), 10d);
        Throws<ArgumentException>(() => schema.Select(rows.ByIndex(0).Get(right.GetField<double>("Choice", "Price"))));
    }),
    ("Whereはleafが共通でも別枝の親宣言を拒否", () =>
    {
        var item = StructureSchema.Define<Item>("shared-leaf", b => b.Scalar("Price", p => p.Price));
        var source = StructureSchema.Define<Report>("parent-branches", _ => { });
        var left = source.Extend(b => b.Group("Choice", p => p.Left[0], item));
        var right = source.Extend(b => b.Group("Choice", p => p.Right[0], item));
        StructureRepeat<Batch, Report> rows = null!;
        var schema = StructureSchema.Define<Batch>("host", b => rows = b.Repeat("Reports", p => p.Reports, left));
        var calls = 0;
        Throws<ArgumentException>(() => rows.Where(right.GetField<double>("Choice", "Price"), value => { calls++; return value > 0; }));
        Equal(0, calls);
        var own = left.GetField<double>("Choice", "Price");
        Values(schema.Select(rows.Where(own, value => value >= 10).Get(own))
            .Read(new([new([new(1, 10, 1)], [new(2, 20, 1)])])), 10d);
    }),
    ("グループへの追加は同名同型の別枝handleを拒否", () =>
    {
        var item = StructureSchema.Define<Item>("shared-leaf", b => b.Scalar("Price", p => p.Price));
        var source = StructureSchema.Define<Report>("parent-branches", _ => { });
        StructureGroup<Report, Item> foreign = null!, own = null!;
        _ = source.Extend(b => foreign = b.Group("Choice", p => p.Left[0], item));
        var target = source.Extend(b => own = b.Group("Choice", p => p.Right[0], item));
        var calls = 0;
        Throws<ArgumentException>(() => target.Extend(foreign, "invalid", b =>
        { calls++; b.Scalar("Computed", p => p.Left[0].Price * 2); }));
        Equal(0, calls);
        StructureField<Report, double> computed = null!;
        var extended = target.Extend(own, "valid", b => computed = b.Scalar("Computed", p => p.Right[0].Price * 2));
        Values(extended.Select(computed).Read(new([new(1, 10, 1)], [new(2, 20, 1)])), 40d);
    }),
    ("繰り返しへの追加は同名同型の別枝handleを拒否", () =>
    {
        var item = StructureSchema.Define<Item>("shared-leaf", b => b.Scalar("Price", p => p.Price));
        var source = StructureSchema.Define<Report>("parent-branches", _ => { });
        StructureRepeat<Report, Item> foreign = null!, own = null!;
        _ = source.Extend(b => foreign = b.Repeat("Rows", p => p.Left, item));
        var target = source.Extend(b => own = b.Repeat("Rows", p => p.Right, item));
        var calls = 0;
        Throws<ArgumentException>(() => target.Extend(foreign, "invalid", b =>
        { calls++; b.Scalar("Computed", p => p.Price * 2); }));
        Equal(0, calls);
        StructureField<Item, double> computed = null!;
        var extended = target.Extend(own, "valid", b => computed = b.Scalar("Computed", p => p.Price * 2));
        Values(extended.Select(own.ByIndex(0).Get(computed)).Read(new([new(1, 10, 1)], [new(2, 20, 1)])), 40d);
    }),
    ("GroupOfは同じleafを置く別枝のグループを拒否", () =>
    {
        StructureField<Item, double> price = null!;
        var item = StructureSchema.Define<Item>("shared-leaf", b => price = b.Scalar("Price", p => p.Price));
        var source = StructureSchema.Define<Report>("parent-branches", _ => { });
        StructureGroup<Report, Item> own = null!, foreign = null!;
        var left = source.Extend(b => own = b.Group("Choice", p => p.Left[0], item));
        _ = source.Extend(b => foreign = b.Group("Choice", p => p.Right[0], item));
        StructureGroup<Batch, Report> group = null!;
        var schema = StructureSchema.Define<Batch>("host", b => group = b.Group("Report", p => p.Reports[0], left));
        Throws<ArgumentException>(() => schema.Select(group.GroupOf(foreign).Get(price)));
        Values(schema.Select(group.GroupOf(own).Get(price)).Read(new([new([new(1, 10, 1)], [new(2, 20, 1)])])), 10d);
    }),
    ("内側Repeatは同じleafを置く別枝の繰り返しを拒否", () =>
    {
        StructureField<Item, double> price = null!;
        var item = StructureSchema.Define<Item>("shared-leaf", b => price = b.Scalar("Price", p => p.Price));
        var source = StructureSchema.Define<Report>("parent-branches", _ => { });
        StructureRepeat<Report, Item> own = null!, foreign = null!;
        var left = source.Extend(b => own = b.Repeat("Rows", p => p.Left, item));
        _ = source.Extend(b => foreign = b.Repeat("Rows", p => p.Right, item));
        StructureRepeat<Batch, Report> rows = null!;
        var schema = StructureSchema.Define<Batch>("host", b => rows = b.Repeat("Reports", p => p.Reports, left));
        Throws<ArgumentException>(() => schema.Select(rows.All().Repeat(foreign).ByIndex(0).Get(price)));
        Values(schema.Select(rows.All().Repeat(own).ByIndex(0).Get(price))
            .Read(new([new([new(1, 10, 1)], [new(2, 20, 1)])])), 10d);
    }),
    ("元の繰り返しhandleで連続追加しても全項目を再探索できる", () =>
    {
        var item = StructureSchema.Define<Item>("item", b => b.Scalar("Price", p => p.Price));
        StructureRepeat<Report, Item> rows = null!;
        var schema = StructureSchema.Define<Report>("report", b => rows = b.Repeat("Left", p => p.Left, p => p.Id, item));
        StructureField<Item, double> first = null!, second = null!;
        var once = schema.Extend(rows, "first-addition", b => first = b.Scalar("First", p => p.Price * 2));
        var twice = once.Extend(rows, "second-addition", b => second = b.Scalar("Second", p => p.Price * 3));
        var input = new Report([new(7, 10, 1)], []);
        var found = twice.GetRepeat<Item>("Left");
        Values(twice.Select(found.ByKey(7).Get(found.Element.GetField<double>("First")),
            found.ByKey(7).Get(found.Element.GetField<double>("Second"))).Read(input), 20d, 30d);
        Values(twice.Select(rows.ByKey(7).Get(first), rows.ByKey(7).Get(second)).Read(input), 20d, 30d);
        Values(once.Select(rows.ByKey(7).Get(first)).Read(input), 20d);
        Throws<ArgumentException>(() => once.Select(rows.ByKey(7).Get(second)));
    }),
    ("RepeatSelfの元handleを通常Extend後も再帰先で使える", () =>
    {
        StructureField<RecursiveItem, double> price = null!;
        StructureRepeat<RecursiveItem, RecursiveItem> children = null!;
        var original = StructureSchema.Define<RecursiveItem>("recursive-owner", b =>
        {
            price = b.Scalar("Price", p => p.Price);
            children = b.RepeatSelf("Children", p => p.Children, p => p.Id);
        });
        StructureField<RecursiveItem, double> computed = null!;
        var extended = original.Extend(b => computed = b.Scalar("Computed", p => p.Price * 2));
        var input = new RecursiveItem(1, 10, [new(2, 20, [new(3, 30, [])])]);
        var selected = extended.Select(children.ByKey(2).Get(price), children.ByKey(2).Get(computed),
            children.ByKey(2).Repeat(children).ByKey(3).Get(computed));
        Values(selected.Read(input), 20d, 40d, 60d);
        Values(original.Select(children.ByKey(2).Get(price)).Read(input), 20d);
        Throws<ArgumentException>(() => original.Select(children.ByKey(2).Get(computed)));
    }),
    ("汎用名のアプリ型があっても公開APIを参照できる", () =>
    {
        _ = new Schema(); _ = new Tree();
        _ = new View(); _ = new Field(); _ = new Group();
        var style = new StructureStyle { Layout = new StructureLayout.Tree() };
        Equal(typeof(StructureLayout), style.Layout.GetType().DeclaringType);
        var schema = StructureSchema.Define<Item>("named", b => b.Scalar("Price", p => p.Price));
        Values(schema.Read(new(1, 2, 3)), 2d);
        var genericNames = new[] { "Schema", "Schema`1", "Tree", "View", "View`1", "Field`2", "Group`2", "Repeat`2", "Row`2", "Selection`1" };
        // Only the qualified layout case may have one of these names. It is
        // not imported by “using Immutive.StructuralView” into the consumer.
        var exported = typeof(StructureSchema).Assembly.GetExportedTypes().Where(type => genericNames.Contains(type.Name));
        Equal(typeof(StructureLayout.Tree), exported.Single());
    })
};
var failed = 0;
foreach (var test in tests)
{
    try { test.Run(); Console.WriteLine("PASS " + test.Name); }
    catch (Exception error) { failed++; Console.WriteLine("FAIL " + test.Name + "\n" + error); }
}
Console.WriteLine($"Composition acceptance: {tests.Length - failed}/{tests.Length} passed.");
return failed == 0 ? 0 : 1;

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}");
}
static void Values(StructureTree result, params double[] expected)
{
    var actual = result.Values.Select(value => (double)value.Value!).ToArray();
    if (!actual.SequenceEqual(expected)) throw new Exception($"Expected [{string.Join(",", expected)}]; actual [{string.Join(",", actual)}]");
}
static void Throws<TException>(Action run) where TException : Exception
{
    try { run(); } catch (TException) { return; }
    throw new Exception("Expected " + typeof(TException).Name);
}

sealed record Item(int Id, double Price, double Factor);
sealed record Report(IReadOnlyList<Item> Left, IReadOnlyList<Item> Right);
sealed record Container(Item? Item);
sealed record Batch(IReadOnlyList<Report> Reports);
sealed record RecursiveItem(int Id, double Price, IReadOnlyList<RecursiveItem> Children);
namespace Consumer
{
    public sealed class Schema;
    public sealed class Tree;
    public sealed class View;
    public sealed class Field;
    public sealed class Group;
}

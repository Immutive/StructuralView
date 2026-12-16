using Immutive.StructuralView;

Matrix();
Jagged();
Flags();
States();
DictionaryKeys();
DisplayId();

static void Matrix()
{
    // 下限が 0 でない配列。実際の添字で一つの測定点を追う。
    var samples = (int[,])Array.CreateInstance(typeof(int), [1, 2], [-2, 5]);
    samples[-2, 5] = 12;
    var before = new Plate(samples);
    var wider = (int[,])Array.CreateInstance(typeof(int), [1, 3], [-2, 5]);
    wider[-2, 5] = 12;
    var after = new Plate(wider);
    var source = StructureSchema.From<Plate>("plate");
    var cells = source.GetRepeat<int>("Samples", "Cells");
    var all = source.Select(cells.All().Get(cells.Element.GetField<int>()));
    Check(all.Read(before).Values.Any(v => v.Value is 12 && v.Path[^1].Key is IReadOnlyList<int> and [-2, 5]));
    Check(source.Compare(before, after).Changes.Single() is
        { Kind: StructureChangeKind.Modified, Path: [{ MemberId: "Samples" }] });

    // 実添字をキーにすれば、周囲の拡張を無視してこの座標だけを比較できる。
    var view = StructureSchema.Define<Plate>("points", b =>
        b.DictionaryValues<Dictionary<(int, int), int>, (int, int), int>("Points", p => Points(p.Samples)));
    var points = view.GetRepeat<int>("Points");
    var selected = view.Select(points.ByKey((-2, 5)).Get(points.Element.GetField<int>()));
    Check(selected.Read(before).Values.Single().Value is 12 && !selected.Compare(before, after).HasChanges);
    Check(selected.Read(new Plate(new int[1, 2])).Values.Single().Status == StructureValueStatus.Missing);
    try { selected.SaveSelection(); throw new Exception("タプルのキーを保存できました。"); }
    catch (NotSupportedException) { }
    Console.WriteLine("矩形配列　座標 (-2, 5) の値は 12 のまま。形状は変更");

    static Dictionary<(int, int), int> Points(int[,] values)
    {
        var points = new Dictionary<(int, int), int>();
        for (int i = values.GetLowerBound(0); i <= values.GetUpperBound(0); i++)
            for (int j = values.GetLowerBound(1); j <= values.GetUpperBound(1); j++)
                points.Add((i, j), values[i, j]);
        return points;
    }
}

static void Jagged()
{
    var schema = StructureSchema.From<Trace>("trace");
    var outer = schema.GetRepeat<int[]?>("Bands");
    var inner = outer.Element.GetRepeat<int>();
    var cell = outer.ByIndex(1).Repeat(inner).ByIndex(0).Get(inner.Element.GetField<int>());
    var selected = schema.RestoreSelection(schema.Select(cell).SaveSelection());
    var before = new Trace([[1, 2], [3]]);
    var after = new Trace([[9], [4, 5]]);
    Check(selected.Compare(before, after).Changes.Single() is
        { Kind: StructureChangeKind.Modified, Path: [_, { Index: 1 }, { Index: 0 }] });
    Check(selected.Read(new Trace([[1], []])).Values.Single().Status == StructureValueStatus.Missing);
    Check(selected.Read(new Trace([[1], null])).Values.Single().Status == StructureValueStatus.NullAncestor);
    Console.WriteLine("ジャグ配列　[1][0] の変更 1 件。空の内側配列と null を区別");
}

static void Flags()
{
    var before = new Access(Right.Read);
    var after = new Access(Right.Read | Right.Write);
    var bits = StructureSchema.From<Access>("bits");
    Check(bits.Compare(before, after).Changes.Single() is
        { Kind: StructureChangeKind.Added, Path: [_, { Key: Right.Write }] });
    var mask = StructureSchema.Define<Access>("mask", b => b.Scalar("Rights", a => a.Rights))
        .Extend(b => b.Scalar("CanRead", a => (a.Rights & Right.Read) != 0));
    var selected = mask.Select(mask.GetField<Right>("Rights"));
    Check(selected.Compare(before, after).Changes.Single().Kind == StructureChangeKind.Modified);
    Check(!mask.Select(mask.GetField<bool>("CanRead")).Compare(before, after).HasChanges);
    Console.WriteLine("Flags　ビット単位では Write の追加。全体では権限の変更");
}

static void States()
{
    var schema = StructureSchema.Define<TestResult>("reading", b =>
    {
        b.Scalar("Reading", t => t.Reading);
        b.Scalar("Amount", t => t.Reading?.Amount);
    });
    var reading = schema.Select(schema.GetField<Reading?>("Reading"));
    var amount = schema.Select(schema.GetField<decimal?>("Amount"));
    var before = new TestResult(new Reading(12m, Quality.Provisional));
    var after = new TestResult(new Reading(12m, Quality.Verified));
    Check(reading.Read(new TestResult(null)).Values.Single() is { Status: StructureValueStatus.Present, Value: null });
    Check(reading.Compare(new TestResult(null), before).Changes.Single().Kind == StructureChangeKind.Modified);
    Check(reading.Compare(before, after).Changes.Single().Kind == StructureChangeKind.Modified);
    Check(!amount.Compare(before, after).HasChanges);
    Console.WriteLine("独自構造体　値は 12 のまま。仮値から確定値への変更 1 件");
}

static void DictionaryKeys()
{
    var before = new Prices(new(StringComparer.OrdinalIgnoreCase) { ["A"] = 10m, ["B"] = 20m });
    var after = new Prices(new(StringComparer.OrdinalIgnoreCase) { ["a"] = 15m, ["C"] = 30m });
    var spelling = StructureSchema.Define<Prices>("spelling", b =>
        b.SetValues<HashSet<string>, string>("Codes", p => p.Items.Keys.ToHashSet(p.Items.Comparer)));
    var changes = spelling.Compare(before, after).Changes.ToArray();
    Check(changes.Length == 3 && changes.Single(c => c.Kind == StructureChangeKind.Modified).Path[1].Key is "a");

    // 商品コードの存在だけを比較する。価格を読み取らず、辞書の照合規則を引き継ぐ。
    var membership = StructureSchema.Define<Prices>("membership", b =>
        b.DictionaryValues<Dictionary<string, bool>, string, bool>("Codes",
            p => p.Items.Keys.ToDictionary(code => code, _ => true, p.Items.Comparer)));
    var keys = membership.Read(before).Values.Select(v => (string)v.Path[1].Key!).Order(StringComparer.Ordinal);
    Check(keys.SequenceEqual(["A", "B"]));
    var delta = membership.Compare(before, after).Changes.ToArray();
    Check(delta.Length == 2 && delta.Single(c => c.Kind == StructureChangeKind.Removed).Path[1].Key is "B"
        && delta.Single(c => c.Kind == StructureChangeKind.Added).Path[1].Key is "C");
    Console.WriteLine("辞書　B を削除、C を追加。表記も比較すると A → a が加わる");
}

static void DisplayId()
{
    var child = StructureSchema.Define<Product>("product", b => b.Scalar("Price", p => p.Price));
    var schema = StructureSchema.Define<Stock>("stock", b => b.Repeat("Products", s => s.Products, p => p.Id, child));
    var before = new Stock([new(7, "A-01", 10m)]);
    var after = new Stock([new(7, "B-02", 15m)]);
    var oldCodes = before.Products.ToDictionary(p => p.Id, p => p.Code);
    var newCodes = after.Products.ToDictionary(p => p.Id, p => p.Code);
    var names = new StructureItemStyle()
        .WithKeyFormat<int>((id, _) => oldCodes[id], StructureSide.Before)
        .WithKeyFormat<int>((id, _) => newCodes[id], StructureSide.After);
    var comparison = schema.Compare(before, after);
    var display = comparison.ForDisplay(new StructureStyle().WithMember<Stock>("Products", names));
    var product = display.Before.Root!.Children.Single().Children.Single();
    Check(product.Name == "A-01" && display.GetCounterpart(product)?.Name == "B-02");
    Check(product.GetSourcePath()[1].Key is 7 && comparison.Changes.Single().Path[^1].MemberId == "Price");
    Console.WriteLine("表示 ID　A-01 と B-02 を同じ商品 7 として照合。変更は価格だけ");
}

static void Check(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? expression = null)
{
    if (!ok) throw new InvalidOperationException(expression);
}

sealed record Plate(int[,] Samples);
sealed record Trace(int[]?[] Bands);
[Flags] enum Right { Read = 1, Write = 2 }
sealed record Access(Right Rights);
enum Quality { Provisional, Verified }
readonly record struct Reading(decimal Amount, Quality Quality);
sealed record TestResult(Reading? Reading);
sealed record Prices(Dictionary<string, decimal> Items);
sealed record Product(int Id, string Code, decimal Price);
sealed record Stock(Product[] Products);

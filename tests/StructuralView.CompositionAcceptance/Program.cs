using Consumer;
using Immutive.StructuralView;

var tests = new (string Name, Action Run)[]
{
    ("単一値の除外は定義と規則を取り除き、元の選択は維持", () =>
    {
        foreach (var source in new[]
        {
            StructureSchema.From<Item>("item"),
            StructureSchema.Define<Item>("item", b =>
            {
                b.Scalar("Price", p => p.Price);
                b.Scalar("Factor", p => p.Factor);
            })
        })
        {
            var price = source.GetField<double>("Price");
            var factor = source.GetField<double>("Factor");
            var original = source.WithFormat(factor, (_, _) => throw new Exception("removed formatter"))
                .WithContract(factor, new(unitId: "factor"));
            var saved = original.Select(factor).SaveSelection();
            var reduced = original.Without(factor);
            var input = new Item(1, 20, 3);
            Values(original.RestoreSelection(saved).Read(input), 3d);
            Values(reduced.RestoreSelection(original.Select(price).SaveSelection()).Read(input), 20d);
            _ = reduced.Read(input).RenderMarkdown();
            Equal(1, original.GetFields().Count(f => f.MemberId == "Factor"));
            Equal(0, reduced.GetFields().Count(f => f.MemberId == "Factor"));
            Throws<ArgumentException>(() => reduced.Select(factor));
            Throws<ArgumentException>(() => reduced.RestoreSelection(saved));
            Throws<ArgumentException>(() => reduced.Extend(b => b.Scalar("Factor", _ => 42d)));
            Throws<ArgumentException>(() => reduced.Extend("new", b => b.Scalar("Factor", _ => 42d)));
            Throws<InvalidOperationException>(() => original.Select(price).Without(factor));
        }
    }),
    ("要素を連続して変換しても、元のキー取得・照合・保存・遅延評価を維持", () =>
    {
        var manualItem = StructureSchema.Define<Part>("part", b =>
        {
            b.Scalar("Code", p => p.Code);
            b.Scalar("Price", p => p.Price);
            b.Scalar("Cost", p => p.Cost);
        });
        var manual = StructureSchema.Define<Stock>("stock", b =>
            b.Repeat("Parts", s => s.Parts, p => p.Code, manualItem, StringComparer.OrdinalIgnoreCase, "code"));
        foreach (var source in new[] { manual, StructureSchema.From<Stock>("stock") })
        {
            var rows = source.GetRepeat<Part>("Parts");
            var cost = rows.Element.GetField<double>("Cost");
            var price = rows.Element.GetField<double>("Price");
            var code = rows.Element.GetField<string>("Code");
            var old = source.Select(rows.ByKey("A").Get(cost)).SaveSelection();
            int transforms = 0, taxes = 0;
            var updated = source.Transform(rows, item =>
            {
                transforms++;
                return item.Without(cost).Extend(b => b.Scalar("Tax", p => { taxes++; return p.Price / 10; }));
            });
            var tax = updated.GetRepeat(rows).Element.GetField<double>("Tax");
            var priced = updated.Transform(rows, item => item.Without(code));
            var key = source == manual ? "a" : "A";
            var selected = priced.Select(rows.ByKey(key).Get(price), rows.ByKey(key).Get(tax));
            var restored = priced.RestoreSelection(selected.SaveSelection());
            Equal(1, transforms);
            Equal(0, taxes);
            Throws<ArgumentException>(() => priced.Select(rows.All().Get(code)));
            Throws<ArgumentException>(() => priced.RestoreSelection(old));
            Throws<ArgumentException>(() => priced.Extend(rows, "again", b => b.Scalar("Code", _ => "wrong")));
            var before = new Stock([new("A", 100), new("B", 200)]);
            var after = new Stock([new("B", 200), new("A", 150)]);
            var tree = restored.Read(before);
            Values(tree, 100, 10);
            Values(tree, 100, 10);
            Equal(1, taxes);
            Equal(3, priced.Compare(before, after).Changes.Count());
            Equal(1, transforms);
            Equal(typeof(string), priced.GetFields().Single().KeyType);
            Equal(3, source.GetDescendants().Count(f => f.Kind == StructureFieldKind.Scalar));
            if (source != manual)
            {
                var stock = new Stock([new("C", 50)]);
                _ = updated.Read(stock).Values.ToArray();
                Equal(1, stock.Parts[0].Reads);
                Equal(typeof(Part[]), updated.Read(stock).Root.Children.Single().ValueType);
            }
        }
    }),
    ("位置と WithKey の変換順に依存せず、独自の比較器と照合規則 ID を維持", () =>
    {
        var source = StructureSchema.From<Inventory>("inventory");
        var rows = source.GetRepeat<Product>("Products");
        var code = rows.Element.GetField<string>("Code");
        var price = rows.Element.GetField<double>("Price");
        var reduced = source.Transform(rows, item => item.Without(item.GetField<double>("Cost")));
        var stock = new Inventory([new("a", 20, 10)]);
        Values(reduced.Select(rows.ByIndex(0).Get(price)).Read(stock), 20);
        var first = source.WithKey(rows, code, StringComparer.OrdinalIgnoreCase, "code");
        var second = reduced.WithKey(rows, code, StringComparer.OrdinalIgnoreCase, "code");
        var json = first.Select(first.GetRepeat(rows).ByKey("A").Get(price)).SaveSelection();
        var transformed = first.Transform(rows, item => item.Without(item.GetField<double>("Cost")));
        Values(second.RestoreSelection(json).Read(stock), 20);
        Values(transformed.RestoreSelection(json).Read(stock), 20);
        Equal(typeof(Product[]), transformed.Read(stock).Root.Children.Single().ValueType);
        Equal(typeof(Product[]), second.Read(stock).Root.Children.Single().ValueType);
        Throws<ArgumentException>(() => reduced.RestoreSelection(json));
        var other = source.WithKey(rows, code, StringComparer.Ordinal, "other");
        Throws<ArgumentException>(() => other.RestoreSelection(json));
        Throws<ArgumentException>(() => transformed.Select(other.GetRepeat(rows).ByKey("A").Get(price)));
    }),
    ("Reflection の IReadOnlyCollection は Transform と WithKey の両順序で宣言型を維持", () =>
    {
        var stock = new ProductCollection([new("a", 20, 10)]);
        var source = StructureSchema.From<ProductCollection>("inventory");
        var rows = source.GetRepeat<Product>("Products");
        var price = rows.Element.GetField<double>("Price");
        StructureSchema<ProductCollection> ByCode(StructureSchema<ProductCollection> schema)
            => schema.WithKey(rows, p => p.Code, StringComparer.OrdinalIgnoreCase, "code");
        StructureSchema<ProductCollection> Reduce(StructureSchema<ProductCollection> schema)
            => schema.Transform(rows, p => p.Without(rows.Element.GetField<double>("Cost")))
                .Transform(rows, p => p.Extend(b => b.Scalar("Tax", x => x.Price / 10)));
        var first = Reduce(ByCode(source));
        var second = ByCode(Reduce(source));
        var json = first.Select(first.GetRepeat(rows).ByKey("A").Get(price)).SaveSelection();
        foreach (var result in new[] { first, second })
        {
            Equal(typeof(IReadOnlyCollection<Product>), result.Read(stock).Root.Children.Single().ValueType);
            Values(result.RestoreSelection(json).Read(stock), 20d);
            Equal(1, result.GetDescendants().Count(f => f.MemberId == "Tax"));
            Equal(0, result.GetDescendants().Count(f => f.MemberId == "Cost"));
        }
    }),
    ("共有したグループの片側を変換し、親の比較規則・書式・契約を引き継ぐ", () =>
    {
        var item = StructureSchema.From<Product>("product");
        var manual = StructureSchema.Define<Pair>("pair", b =>
        {
            b.Group("Left", p => p.Left, item);
            b.Group("Right", p => p.Right, item);
        });
        foreach (var source in new[] { manual, StructureSchema.From<Pair>("pair") })
        {
            var left = source.GetGroup<Product>("Left");
            var code = source.GetField<string>("Left", "Code");
            var cost = source.GetField<double>("Left", "Cost");
            var original = source.WithComparer(code, StringComparer.OrdinalIgnoreCase, "ignore-case")
                .WithFormat(code, (s, _) => "custom-" + s)
                .WithFormat(cost, (_, _) => throw new Exception("removed format"));
            var result = original.Transform(left, p => p.Without(left.Definition.GetField<double>("Cost")));
            var before = new Pair(new("A", 10, 5), new("A", 20, 10));
            var after = new Pair(new("a", 10, 6), new("a", 20, 11));
            Equal(2, result.Compare(before, after).Changes.Count());
            Equal(true, result.Read(before).RenderMarkdown().Contains("custom-A"));
            Equal("ignore-case", result.GetField<string>("Left", "Code").Info.Contract?.ComparisonId);
            Equal(1, result.GetDescendants().Count(f => f.MemberId == "Cost"));
            Equal(2, original.GetDescendants().Count(f => f.MemberId == "Cost"));
            Throws<ArgumentException>(() => result.Extend(left, "again", b => b.Scalar("Cost", _ => 42d)));
            Throws<ArgumentException>(() => result.Transform(left, _ => left.Definition));
            Throws<ArgumentException>(() => result.Transform(left, _ => null!));
            Throws<InvalidOperationException>(() => result.Transform(left, p => p.Select(p.GetField<string>("Code"))));
            Throws<InvalidOperationException>(() => result.Select(code).Transform(left, p => p));
        }
    }),
    ("削除 ID を再追加する例外を捕捉しても、古い選択は復活しない", () =>
    {
        var source = StructureSchema.Define<Item>("item", b => b.Scalar("Price", p => p.Price));
        var price = source.GetField<double>("Price");
        var saved = source.Select(price).SaveSelection();
        var result = source.Without(price).Extend(b =>
        {
            Throws<ArgumentException>(() => b.Scalar("Price", _ => 42d));
            b.Scalar("Factor", p => p.Factor);
        });
        Throws<ArgumentException>(() => result.RestoreSelection(saved));
        Values(result.Read(new Item(1, 2, 3)), 3);
    }),
    ("変換後の入力変換と独立 ID の追加は、項目を落とさず利用できる", () =>
    {
        var source = StructureSchema.From<Inventory>("inventory");
        var rows = source.GetRepeat<Product>("Products");
        var price = rows.Element.GetField<double>("Price");
        var revised = source.Transform(rows, p => p.Without(rows.Element.GetField<double>("Cost")));
        var selected = revised.Select(rows.ByIndex(0).Get(price)).SaveSelection();
        int maps = 0, calls = 0;
        var mapped = revised.MapSource<Product>(p => { maps++; return new([p]); });
        var extra = revised.Extend("count", b => b.Scalar("Count", x => x.Products.Length));
        Throws<NotSupportedException>(() => mapped.Transform(mapped.GetRepeat<Product>("Products"), p => { calls++; return p; }));
        Throws<NotSupportedException>(() => extra.Transform(rows, p => { calls++; return p; }));
        Throws<NotSupportedException>(() => source.Transform(rows, p => p.Extend("addition", b => b.Scalar("Tax", _ => 1d))));
        var tree = mapped.RestoreSelection(selected).Read(new("A", 10, 5));
        Equal(0, maps);
        Equal(0, calls);
        Values(tree, 10);
        Values(tree, 10);
        Equal(1, maps);
        Values(extra.RestoreSelection(selected).Read(new([new("A", 10, 5)])), 10);
        Equal(1, extra.GetFields().Count(f => f.MemberId == "Count"));
    }),
    ("再帰定義では子孫でも単一値を除外し、自己参照だけの変換は拒否", () =>
    {
        StructureRepeat<RecursiveItem, RecursiveItem> children = null!;
        var source = StructureSchema.Define<RecursiveItem>("tree", b =>
        {
            b.Scalar("Price", p => p.Price);
            b.Scalar("Id", p => p.Id);
            children = b.RepeatSelf("Children", p => p.Children, p => p.Id);
        });
        var price = source.GetField<double>("Price");
        var saved = source.Select(children.ByKey(2).Get(price)).SaveSelection();
        var reduced = source.Without(price);
        var input = new RecursiveItem(1, 5, [new(2, 10, [])]);
        Values(source.RestoreSelection(saved).Read(input), 10);
        Equal(2, reduced.Read(input).Values.Count());
        Throws<ArgumentException>(() => reduced.RestoreSelection(saved));
        int calls = 0;
        Throws<NotSupportedException>(() => source.Transform(children, child => { calls++; return child; }));
        var reflected = StructureSchema.From<RecursiveItem>("tree");
        Throws<NotSupportedException>(() => reflected.Without(reflected.GetField<double>("Price")));
        Equal(0, calls);
    }),
    ("入れ子の対象を渡す場合は外側から変換し、無効な指定では利用側を呼ばない", () =>
    {
        var source = StructureSchema.From<Batch>("batch");
        var reports = source.GetRepeat<Report>("Reports");
        var left = reports.Element.GetRepeat<Item>("Left");
        var cost = left.Element.GetField<double>("Factor");
        var current = source.Transform(reports, r => r.Transform(left, i => i.Without(cost)));
        var input = new Batch([new([new(1, 10, 2)], [new(1, 20, 3)])]);
        var removed = reports.All().Repeat(left).All().Get(cost);
        Values(source.Select(removed).Read(input), 2);
        Throws<ArgumentException>(() => current.Select(removed));
        var right = reports.Element.GetRepeat<Item>("Right");
        var factor = right.Element.GetField<double>("Factor");
        Values(current.Select(reports.All().Repeat(right).All().Get(factor)).Read(input), 3);
        var foreign = StructureSchema.From<Batch>("batch").GetRepeat<Report>("Reports");
        var amounts = StructureSchema.Define<Item>("amounts", b =>
            b.RepeatValues<double[], double>("Prices", i => [i.Price]));
        int calls = 0;
        Throws<ArgumentException>(() => source.Transform(reports.ByIndex(0).Repeat(left), p => { calls++; return p; }));
        Throws<ArgumentException>(() => source.Transform(foreign, r => { calls++; return r; }));
        Throws<ArgumentException>(() => amounts.Transform(amounts.GetRepeat<double>("Prices"), p => { calls++; return p; }));
        Equal(0, calls);
    }),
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
    ("別の階層から古い一覧を指定しても、除外した計算項目の ID は再登録できない", () =>
    {
        var source = StructureSchema.From<Batch>("batch");
        var reports = source.GetRepeat<Report>("Reports");
        var left = reports.Element.GetRepeat<Item>("Left");
        var nested = reports.All().Repeat(left);
        StructureField<Item, double> tax = null!;
        var added = source.Transform(reports, report => report.Transform(left,
            item => item.Extend(b => tax = b.Scalar("Tax", x => x.Price / 10))));
        var saved = added.Select(nested.All().Get(tax)).SaveSelection();
        var reduced = added.Transform(reports, report => report.Transform(left, item => item.Without(tax)));
        Throws<ArgumentException>(() => reduced.RestoreSelection(saved));
        Throws<ArgumentException>(() => reduced.Extend(nested, "again", b => b.Scalar("Tax", _ => 999d)));
        StructureField<Item, double> fee = null!;
        var extended = reduced.Extend(nested, "fee", b => fee = b.Scalar("Fee", x => x.Price / 20));
        Values(extended.Select(nested.All().Get(fee)).Read(new([new([new(1, 100, 1)], [])])), 5d);
        Throws<ArgumentException>(() => extended.RestoreSelection(saved));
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
sealed record Inventory(Product[] Products);
sealed record ProductCollection(IReadOnlyCollection<Product> Products);
sealed record Product(string Code, double Price, double Cost);
sealed record Pair(Product Left, Product Right);
sealed record Stock(Part[] Parts);
sealed class Part(string code, double price)
{
    [StructureSchemaIgnore] public int Reads { get; private set; }
    [StructureSchemaKey] public string Code { get { Reads++; return code; } }
    public double Price => price;
    public double Cost => throw new Exception("removed getter");
}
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

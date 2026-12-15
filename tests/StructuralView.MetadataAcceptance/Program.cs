using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Immutive.StructuralView;

// 公開APIだけで、入力なし探索・項目規則・帳票値・定義監査の意味を検証する。
var failures = new List<string>();
var passed = 0;
var invariant = CultureInfo.InvariantCulture;

Run("入力なしの探索で型・階層・言語別表示名を取得", () =>
{
    var reads = 0;
    StructureField<Invoice, double> raw = null!;
    var element = StructureSchema.Define<Invoice>("metadata-item", b =>
        raw = b.Scalar("Raw", x => { reads++; return x.Raw; },
            c => c.TwoLetterISOLanguageName == "ja" ? "価格" : "Reading"));
    var schema = StructureSchema.Define<Batch>("metadata", b =>
    {
        b.Group("Primary", x => { reads++; return x.Primary; }, element);
        b.Repeat("Rows", x => { reads++; return x.Rows; }, x => x.Name, element);
    });
    var roots = schema.GetFields().ToArray();
    Equal(2, roots.Length);
    var primary = roots.Single(f => f.MemberId == "Primary");
    var rows = roots.Single(f => f.MemberId == "Rows");
    Equal(StructureFieldKind.Group, primary.Kind);
    Equal(StructureFieldKind.Repeated, rows.Kind);
    Equal(StructureRepeatKind.KeyedSequence, rows.Repetition);
    Equal(typeof(Invoice), rows.ElementType);
    Equal(typeof(string), rows.KeyType);
    var nested = schema.GetFields(primary).Single();
    Equal(schema.Id, nested.SchemaId);
    Equal(element.Id, raw.Info.SchemaId);
    Equal(primary.Id, schema.GetParent(nested)!.Id);
    Equal(null, schema.GetParent(primary));
    Equal("価格", nested.GetDisplayName(CultureInfo.GetCultureInfo("ja-JP")));
    Equal("Reading", raw.Info.GetDisplayName(CultureInfo.GetCultureInfo("en-US")));
    Assert(schema.GetDescendants().Count(f => f.MemberId == "Raw") == 2, "同じ子定義の二つの配置を探索できること。");
    Equal(0, reads);
});

Run("保存したメタデータの親と派生定義の規則を混同しない", () =>
{
    var reads = 0;
    var element = StructureSchema.Define<Invoice>("metadata-derived-item", b =>
        b.Scalar("Raw", x => { reads++; return x.Raw; }, contract: new(unitId: "V")));
    var original = StructureSchema.Define<Batch>("metadata-derived", b =>
    {
        b.Group("Primary", x => { reads++; return x.Primary; }, element);
        b.Repeat("Rows", x => { reads++; return x.Rows; }, x => x.Name, element);
    });
    var nested = original.GetField<double>("Primary", "Raw");
    var saved = nested.Info;
    var primary = original.GetParent(saved)!;
    Equal("Primary", primary.MemberId);
    Equal(null, original.GetParent(primary));

    var rows = original.GetFields().Single(f => f.MemberId == "Rows");
    var row = original.GetFields(rows).Single();
    var rowValue = original.GetFields(row).Single();
    var rowParent = original.GetParent(rowValue)!;
    Equal(row.Id, rowParent.Id);
    Equal(rows.Id, original.GetParent(rowParent)!.Id);
    Equal(null, original.GetParent(original.GetParent(rowParent)!));

    var derived = original.WithContract(nested, new(unitId: "USD", calculationId: "derived"))
        .WithComparer(nested, new RoundedDoubleComparer(), "round-1");
    var changed = derived.GetField<double>("Primary", "Raw").Info;
    Equal("V", saved.Contract!.UnitId);
    Equal(null, saved.Contract.ComparisonId);
    Equal("USD", changed.Contract!.UnitId);
    Equal("derived", changed.Contract.CalculationId);
    Equal("round-1", changed.Contract.ComparisonId);

    // Existing declarations are reusable across derived views, but metadata
    // returned there must describe the destination schema's current rules.
    var derivedParent = derived.GetParent(saved)!;
    var described = derived.GetFields(derivedParent).Single();
    Equal(changed.Contract, described.Contract);
    Equal("V", original.GetFields(derivedParent).Single().Contract!.UnitId);
    Parallel.For(0, 16, _ =>
    {
        Equal(primary.Id, original.GetParent(saved)!.Id);
        Equal(derivedParent.Id, derived.GetParent(changed)!.Id);
        Equal(rows.Id, original.GetParent(original.GetParent(rowValue)!)!.Id);
    });
    Equal(0, reads);

    var before = new Batch(new("A", 1.11), []);
    var after = new Batch(new("A", 1.12), []);
    Assert(original.Compare(before, after).HasChanges, "元の比較規則を維持すること。");
    Assert(!derived.Compare(before, after).HasChanges, "新しいメタデータと比較規則が同じ派生定義を表すこと。");
});

Run("項目メタデータの保持で無関係のGetter状態を保持しない", () =>
{
    foreach (var fromHandle in new[] { false, true })
    {
        var (info, unrelatedState) = DetachedMetadata(fromHandle);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert(!unrelatedState.IsAlive, "FieldInfoから定義全体や無関係のGetterへ強い参照を残さないこと。");
        Equal("Raw", info.MemberId);
        Equal(typeof(double), info.ValueType);
        GC.KeepAlive(info);
    }
});

Run("基本型と数値性を入力なしに判定", () =>
{
    var schema = StructureSchema.Define<NumericMetadata>("numeric", b =>
    {
        b.Scalar("Number", x => x.Number);
        b.Scalar("Nullable", x => x.Nullable);
        b.Scalar("Flag", x => x.Flag);
        b.Scalar("State", x => x.State);
        b.Scalar("Report", x => x.Report);
        b.Scalar("NullableReport", x => x.NullableReport);
    });
    var fields = schema.GetFields().ToDictionary(f => f.MemberId!);
    Equal(typeof(double), fields["Number"].BasicType);
    Equal(typeof(double?), fields["Nullable"].BasicType);
    Assert(fields["Number"].IsNumeric && fields["Nullable"].IsNumeric, "通常の数値とnull許容数値は数値であること。");
    Assert(!fields["Flag"].IsNumeric && !fields["State"].IsNumeric, "boolと列挙型を数値扱いしないこと。");
    Equal(typeof(StructureReportValue<double>), fields["Report"].ValueType);
    Equal(typeof(double), fields["Report"].BasicType);
    Equal(typeof(double?), fields["NullableReport"].BasicType);
    Assert(fields["Report"].IsNumeric && fields["NullableReport"].IsNumeric, "帳票値の基本型で数値性を判定すること。");
});

Run("書式設定を再利用しても表示時のCultureとUICultureを使う", () =>
{
    var reads = 0;
    var formats = 0;
    StructureField<Invoice, double> raw = null!;
    var original = StructureSchema.Define<Invoice>("render-culture", b =>
        raw = b.Scalar("Raw", x => { reads++; return x.Raw; },
            c => c.TwoLetterISOLanguageName == "ja" ? "価格" : "Reading"));
    var configured = original.WithFormat(raw, (value, culture) =>
    {
        formats++;
        return "formatted:" + value.ToString("F1", culture);
    });
    var result = configured.Read(new("A", 12.34));
    Equal(0, reads);
    Equal(0, formats);
    var previousCulture = CultureInfo.CurrentCulture;
    var previousUICulture = CultureInfo.CurrentUICulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ja-JP");
        var french = result.RenderMarkdown();
        Assert(french.Contains("formatted:12,3", StringComparison.Ordinal) &&
            french.Contains("価格", StringComparison.Ordinal), "Read後に設定した表示カルチャを使うこと。");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var english = result.RenderMarkdown();
        Assert(english.Contains("formatted:12.3", StringComparison.Ordinal) &&
            english.Contains("Reading", StringComparison.Ordinal), "同じ結果の次の出力も現在のカルチャを使うこと。");
        Equal(1, reads);
        Equal(2, formats);
        var changed = configured.WithFormat(raw, (_, culture) => "changed:" + culture.Name);
        var changedText = changed.Read(new("A", 12.34)).RenderMarkdown();
        Assert(changedText.Contains("changed:en-US", StringComparison.Ordinal), "派生スキーマの書式を分離すること。");
        var selectedText = configured.Select(raw).Read(new("A", 12.34)).RenderMarkdown();
        Assert(selectedText.Contains("formatted:12.3", StringComparison.Ordinal), "元のスキーマの選択後にも元の書式を保持すること。");
        Assert(!original.Read(new("A", 12.34)).RenderMarkdown().Contains("formatted:", StringComparison.Ordinal),
            "未設定のスキーマを変更しないこと。");
    }
    finally
    {
        CultureInfo.CurrentCulture = previousCulture;
        CultureInfo.CurrentUICulture = previousUICulture;
    }
});

Run("定義探索と書式設定の初回利用を並行しても入力と言語を共有しない", () =>
{
    var reads = 0;
    StructureField<Invoice, double> raw = null!;
    var schema = StructureSchema.Define<Invoice>("concurrent-definition", b =>
        raw = b.Scalar("Raw", x => { Interlocked.Increment(ref reads); return x.Raw; },
            c => c.TwoLetterISOLanguageName == "ja" ? "価格" : "Reading"))
        .WithFormat(raw, (value, culture) => value.ToString("F1", culture));
    Parallel.For(0, 24, index =>
    {
        var french = index % 2 == 0;
        var culture = CultureInfo.GetCultureInfo(french ? "fr-FR" : "en-US");
        var uiCulture = CultureInfo.GetCultureInfo(french ? "ja-JP" : "en-US");
        var result = schema.Select(raw).Read(new("A", index + 0.25));
        var text = result.RenderMarkdown(new() { Culture = culture, UICulture = uiCulture });
        Assert(text.Contains((index + 0.25).ToString("F1", culture), StringComparison.Ordinal) &&
            text.Contains(french ? "価格" : "Reading", StringComparison.Ordinal), "各呼び出しの値と言語を保つこと。");
        Equal(index + 0.25, result.Values.Single().Value);
    });
    Equal(24, reads);
});

Run("再帰する定義は深さを明示して探索", () =>
{
    var schema = StructureSchema.Define<Tree>("tree-metadata", b =>
    {
        b.Scalar("Value", x => x.Value);
        b.RepeatSelf("Children", x => x.Children, x => x.Id);
    });
    Assert(schema.IsRecursive, "再帰を入力なしに認識すること。");
    Throws<InvalidOperationException>(() => schema.GetDescendants().ToArray());
    var fields = schema.GetDescendants(maxDepth: 6).ToArray();
    Assert(fields.Length > 2 && fields.Length < 20, "有限の深さで探索が完了すること。");
});

Run("帳票値の状態は表示が同じでも別の値", () =>
{
    var schema = StructureSchema.Define<ReportInput>("report-state", b => b.Scalar("Result", x => x.Result));
    StructureReportValue<double>[] states = [new StructureReportValue<double>.Value(12),
        new StructureReportValue<double>.Text("12"), new StructureReportValue<double>.Unavailable("NA"),
        new StructureReportValue<double>.Error("NA")];
    for (var index = 0; index < states.Length; index++)
    {
        var state = states[index];
        Assert(!schema.Compare(new(state), new(state)).HasChanges, "同じ状態と内容に差分を作らないこと。");
        if (index > 0) Assert(schema.Compare(new(states[index - 1]), new(state)).HasChanges, "状態の変更を検出すること。");
    }
    Assert(schema.Compare(new(new StructureReportValue<double>.Error("E1", "before")),
        new(new StructureReportValue<double>.Error("E1", "after"))).HasChanges, "エラー詳細の変更を比較すること。");
    Throws<ArgumentException>(() => new StructureReportValue<double>.Unavailable(" "));
    Throws<ArgumentNullException>(() => new StructureReportValue<double>.Text(null!));
});

Run("帳票の通常値nullと格納値nullを区別", () =>
{
    var schema = StructureSchema.Define<NullableReportInput>("report-null", b => b.Scalar("Result", x => x.Result));
    var presentNull = new StructureReportValue<double?>.Value(null);
    var result = schema.Read(new(presentNull)).Values.Single();
    Equal(StructureValueStatus.Present, result.Status);
    Assert(result.Value is StructureReportValue<double?>.Value { Data: null }, "通常値nullの状態を保つこと。");
    Assert(schema.Compare(new(presentNull), new(null)).HasChanges, "格納値nullとは区別すること。");
    Equal(StructureValueStatus.Present, schema.Read(new(null)).Values.Single().Status);
});

Run("Reflectionでも帳票値を一項目として認識", () =>
{
    var schema = StructureSchema.From<ReportInput>("reflection-report");
    var field = schema.GetField<StructureReportValue<double>?>("Result");
    Equal(StructureFieldKind.Scalar, field.Info.Kind);
    Equal(typeof(double), field.Info.BasicType);
    var value = new StructureReportValue<double>.Value(12.5);
    Equal(value, schema.Read(new(value)).Values.Single().Value);
    var text = schema.Read(new(value)).RenderMarkdown(new() { Culture = invariant, UICulture = invariant, NumberFormat = "F1" });
    Assert(text.Contains("12.5", StringComparison.Ordinal), "通常値に数値書式を適用すること。");
    var concrete = StructureSchema.From<ConcreteReportInput>("concrete-report");
    var info = concrete.GetField<StructureReportValue<double>.Value>("Result").Info;
    Equal(StructureFieldKind.Scalar, info.Kind);
    Equal(typeof(double), info.BasicType);
    Assert(info.IsNumeric, "具象caseの宣言でも基本型を保持すること。");
    var concreteText = concrete.Read(new(new(12.34))).RenderMarkdown(new() { Culture = invariant, UICulture = invariant, NumberFormat = "F1" });
    Assert(concreteText.Contains("12.3", StringComparison.Ordinal) && !concreteText.Contains("12.34", StringComparison.Ordinal),
        "具象caseを構造へ分解せず、通常値に数値書式を適用すること。");
});

Run("項目ごとの比較規則を選択と全体比較へ適用", () =>
{
    StructureField<Invoice, double> raw = null!;
    var original = StructureSchema.Define<Invoice>("comparison", b =>
    {
        raw = b.Scalar("Raw", x => x.Raw);
        b.Scalar("Other", x => x.Other);
    });
    var configured = original.WithComparer(raw, new RoundedDoubleComparer(), "round-1");
    var before = new Invoice("A", 1.21, 7);
    var after = new Invoice("A", 1.24, 8);
    Equal(2, original.Compare(before, after).Changes.Count());
    Equal(1, configured.Compare(before, after).Changes.Count());
    Assert(!configured.Select(raw).Compare(before, after).HasChanges, "型付き選択にも比較規則を適用すること。");
    Equal("round-1", configured.GetFields().Single(f => f.MemberId == "Raw").Contract!.ComparisonId);
    Assert(raw.Info.Contract is null, "元の項目ハンドルの定義を変更しないこと。");
});

Run("項目の比較規則は繰り返しのキー照合を変更しない", () =>
{
    StructureField<Invoice, string> name = null!;
    var item = StructureSchema.Define<Invoice>("key-item", b => name = b.Scalar("Name", x => x.Name))
        .WithComparer(name, StringComparer.OrdinalIgnoreCase, "ignore-case-value");
    var schema = StructureSchema.Define<Batch>("key-separation", b => b.Repeat("Rows", x => x.Rows, x => x.Name, item));
    var before = new Invoice("A", 1);
    var after = new Invoice("a", 1);
    var changes = schema.Compare(new(before, [before]), new(after, [after])).Changes.ToArray();
    Equal(1, changes.Count(c => c.Kind == StructureChangeKind.Removed));
    Equal(1, changes.Count(c => c.Kind == StructureChangeKind.Added));
});

Run("比較規則の再指定は新しいスキーマだけを変更", () =>
{
    StructureField<Invoice, double> raw = null!;
    var original = StructureSchema.Define<Invoice>("replace-comparer", b =>
        raw = b.Scalar("Raw", x => x.Raw, comparer: new RoundedDoubleComparer()));
    var exact = original.WithComparer(raw, EqualityComparer<double>.Default, "exact");
    var rounded = exact.WithComparer(raw, new RoundedDoubleComparer(), "round-1")
        .WithFormat(raw, (value, culture) => value.ToString("F1", culture));
    var before = new Invoice("A", 1.21);
    var after = new Invoice("A", 1.24);
    Assert(!original.Compare(before, after).HasChanges, "Builderの規則を変更しないこと。");
    Assert(exact.Compare(before, after).HasChanges, "既存の規則を置き換えられること。");
    Assert(!rounded.Compare(before, after).HasChanges, "後から置き換えた規則を全体へ適用すること。");
    Assert(!rounded.Select(raw).Compare(before, after).HasChanges, "後から置き換えた規則を選択へ適用すること。");
    var undeclared = exact.WithComparer(raw, new RoundedDoubleComparer());
    Assert(undeclared.GetFields().Single().Contract?.ComparisonId is null, "規則を変えてIDを省略した場合、以前の意味IDを流用しないこと。");
});

Run("Builderの独自書式を全体・選択・比較で共有", () =>
{
    StructureField<Invoice, double> raw = null!;
    var formats = 0;
    var schema = StructureSchema.Define<Invoice>("field-format", b => raw = b.Scalar("Raw", x => x.Raw,
        format: (value, culture) => { formats++; return value.ToString("F1", culture) + " kg"; }));
    var style = new StructureStyle { Culture = CultureInfo.GetCultureInfo("de-DE"), UICulture = invariant, NumberFormat = "F0" };
    var before = new Invoice("A", 12.41);
    var after = new Invoice("A", 12.44);
    Assert(schema.Read(before).RenderMarkdown(style).Contains("12,4 kg", StringComparison.Ordinal), "項目固有書式と数値カルチャを優先すること。");
    Equal(1, formats);
    Assert(schema.Select(raw).Read(before).RenderHtml(style).Contains("12,4 kg", StringComparison.Ordinal), "選択後も既定書式を維持すること。");
    var comparison = schema.Compare(before, after);
    Assert(comparison.HasChanges, "同じ表示へ丸められても元値の差分を維持すること。");
    Assert(comparison.RenderMarkdown(style).Contains("12,4 kg", StringComparison.Ordinal), "比較にも同じ書式を使うこと。");
});

Run("後から指定した書式と比較規則を子スキーマの利用先へ引き継ぐ", () =>
{
    StructureField<Invoice, double> raw = null!;
    var original = StructureSchema.Define<Invoice>("child-rule", b => raw = b.Scalar("Raw", x => x.Raw));
    var child = original.WithComparer(raw, new RoundedDoubleComparer(), "round-1")
        .WithFormat(raw, (value, culture) => value.ToString("F1", culture) + " mV")
        .WithContract(raw, new(unitId: "USD", comparisonId: "round-1", meaningId: "unit-price"));
    StructureGroup<Batch, Invoice> primary = null!;
    StructureRepeat<Batch, Invoice> rows = null!;
    var schema = StructureSchema.Define<Batch>("child-rule-root", b =>
    {
        primary = b.Group("Primary", x => x.Primary, child);
        rows = b.Repeat("Rows", x => x.Rows, x => x.Name, child);
    });
    var a = new Invoice("A", 1.21);
    var b = new Invoice("A", 1.24);
    Assert(!schema.Compare(new(a, [a]), new(b, [b])).HasChanges, "グループと各行の値比較規則を維持すること。");
    var selection = schema.Select(primary.Get(raw), rows.ByKey("A").Get(raw));
    var markdown = selection.Read(new(a, [a])).RenderMarkdown(new() { Culture = invariant, UICulture = invariant });
    Equal(2, Count(markdown, "1.2 mV"));
    Equal(2, schema.GetDescendants().Count(f => f.Contract?.UnitId == "USD"));
    var snapshot = schema.ExportStructure(TypeId);
    Assert(snapshot.ToJson().Contains("unit-price", StringComparison.Ordinal), "配置後の意味IDを保存すること。");
});

Run("再帰要素でもBuilderの比較規則と書式を維持", () =>
{
    var schema = StructureSchema.Define<Tree>("recursive-rules", b =>
    {
        b.Scalar("Value", x => x.Value, comparer: new RoundedDoubleComparer(),
            format: (value, culture) => value.ToString("F1", culture) + " V", contract: new(comparisonId: "round-1"));
        b.RepeatSelf("Children", x => x.Children, x => x.Id);
    });
    var before = new Tree("root", 1.21, [new("child", 2.31, [new("leaf", 3.41, [])])]);
    var after = new Tree("root", 1.24, [new("child", 2.34, [new("leaf", 3.44, [])])]);
    Assert(!schema.Compare(before, after).HasChanges, "再帰先にも型付き規則を適用すること。");
    var text = schema.Read(before).RenderMarkdown(new() { Culture = invariant, UICulture = invariant });
    Assert(text.Contains("1.2 V", StringComparison.Ordinal) && text.Contains("2.3 V", StringComparison.Ordinal) &&
        text.Contains("3.4 V", StringComparison.Ordinal), "再帰先にも既定書式を適用すること。");
    Equal(0, schema.ExportStructure(TypeId).Compare(schema.ExportStructure(TypeId)).Count);
});

Run("帳票値の書式を状態ごとに指定しても差分は状態コードで比較", () =>
{
    StructureField<ReportInput, StructureReportValue<double>?> result = null!;
    var schema = StructureSchema.Define<ReportInput>("report-format", b => result = b.Scalar("Result", x => x.Result))
        .WithFormat(result, (value, culture) => value switch
        {
            StructureReportValue<double>.Unavailable => culture.TwoLetterISOLanguageName == "ja" ? "取得不可" : "Unavailable",
            StructureReportValue<double>.Error => "Error",
            _ => value?.ToString("F2", culture)
        });
    var text = schema.Read(new(new StructureReportValue<double>.Unavailable("NO_ITEM")))
        .RenderMarkdown(new() { Culture = CultureInfo.GetCultureInfo("ja-JP"), UICulture = invariant, NumberFormat = "F0" });
    Assert(text.Contains("取得不可", StringComparison.Ordinal), "帳票値の格納型を受け取る独自書式を使用すること。");
    var comparison = schema.Compare(new(new StructureReportValue<double>.Unavailable("NO_ITEM")),
        new(new StructureReportValue<double>.Unavailable("INVALID_RANGE")));
    Assert(comparison.HasChanges, "翻訳後に同じ表示でもコードの変更を比較すること。");
    var formattedNumber = schema.Select(result).Read(new(new StructureReportValue<double>.Value(1.234)))
        .RenderMarkdown(new() { Culture = invariant, UICulture = invariant, NumberFormat = "F0" });
    Assert(formattedNumber.Contains("1.23", StringComparison.Ordinal), "帳票値の項目固有書式を優先すること。");
});

Run("書式のnullは既定表示へ委譲しGetter例外は帳票エラーへ変換しない", () =>
{
    StructureField<Invoice, double> raw = null!;
    var schema = StructureSchema.Define<Invoice>("format-fallback", b => raw = b.Scalar("Raw", x => x.Raw))
        .WithFormat(raw, (_, _) => null);
    var text = schema.Read(new("A", 12.34)).RenderMarkdown(new() { Culture = invariant, UICulture = invariant, NumberFormat = "F1" });
    Assert(text.Contains("12.3", StringComparison.Ordinal), "nullを返したら全体の数値書式へ委譲すること。");
    var bad = StructureSchema.Define<ReportInput>("getter-error", b =>
        b.Scalar<StructureReportValue<double>?>("Result", _ => throw new InvalidOperationException("getter-failed")));
    var result = bad.Read(new(null));
    Throws<InvalidOperationException>(() => result.Values.ToArray());
    Throws<InvalidOperationException>(() => result.RenderMarkdown());
});

Run("表示順の指定は差分の値を変更しない", () =>
{
    var schema = StructureSchema.Define<Invoice>("order", b =>
    {
        b.Scalar("Raw", x => x.Raw, order: 20);
        b.Scalar("Other", x => x.Other, order: 10);
    });
    var text = schema.Read(new("A", 123.4, 987.6)).RenderMarkdown(new() { Culture = invariant, UICulture = invariant });
    Assert(text.IndexOf("Other", StringComparison.Ordinal) < text.IndexOf("Raw", StringComparison.Ordinal), "指定した順序で表示すること。");
    var change = schema.Compare(new("A", 1, 2), new("A", 3, 2)).Changes.Single();
    Equal(1d, change.Before!.Value);
    Equal(3d, change.After!.Value);
});

Run("構造JSONは入力を読まずに保存・復元・比較", () =>
{
    var reads = 0;
    var schema = StructureSchema.Define<Invoice>("snapshot", b => b.Scalar("Raw", x => { reads++; return x.Raw; },
        contract: new(unitId: "USD", calculationId: "integration-v1", comparisonId: "exact-v1", meaningId: "item-price")));
    var snapshot = schema.ExportStructure(TypeId);
    var json = snapshot.ToJson();
    var restored = StructureDefinitionSnapshot.FromJson(json);
    Equal("snapshot", restored.SchemaId);
    Equal(2, restored.Version);
    Equal(0, snapshot.Compare(restored).Count);
    Equal(0, reads);
    Assert(json.Contains("integration-v1", StringComparison.Ordinal), "監査用の明示IDを含めること。");
});

Run("構造監査で型の変更・追加・削除を分類", () =>
{
    var before = StructureSchema.Define<Invoice>("snapshot-shape", b =>
    {
        b.Scalar("Raw", x => x.Raw);
        b.Scalar("Old", x => x.Other);
    }).ExportStructure(TypeId);
    var after = StructureSchema.Define<Invoice>("snapshot-shape", b =>
    {
        b.Scalar("Raw", x => (decimal)x.Raw);
        b.Scalar("New", x => x.Name);
    }).ExportStructure(TypeId);
    var changes = before.Compare(StructureDefinitionSnapshot.FromJson(after.ToJson()));
    Equal(3, changes.Count);
    Equal(1, changes.Count(c => c.Kind == StructureDefinitionChangeKind.Added));
    Equal(1, changes.Count(c => c.Kind == StructureDefinitionChangeKind.Removed));
    var modified = changes.Single(c => c.Kind == StructureDefinitionChangeKind.Modified);
    Equal(before.SchemaId, modified.SchemaId);
    Equal(null, modified.After!.ParentSchemaId);
    Equal("System.Double", modified.Before!.ValueTypeId);
    Equal("System.Decimal", modified.After!.ValueTypeId);
});

Run("意味の識別子の変更を表示変更から独立して監査", () =>
{
    StructureField<Invoice, double> raw = null!;
    var schema = StructureSchema.Define<Invoice>("snapshot-contract", b => raw = b.Scalar("Raw", x => x.Raw,
        contract: new(unitId: "USD", calculationId: "calc-1", comparisonId: "cmp-1", meaningId: "price")));
    var before = schema.ExportStructure(TypeId);
    var changed = schema.WithContract(raw, new(unitId: "V", calculationId: "calc-2", comparisonId: "cmp-2", meaningId: "height"));
    var diff = before.Compare(changed.ExportStructure(TypeId)).Single();
    Equal(StructureDefinitionChangeKind.Modified, diff.Kind);
    Equal("USD", diff.Before!.UnitId);
    Equal("V", diff.After!.UnitId);
    Equal("calc-2", diff.After.CalculationId);
    Equal("cmp-2", diff.After.ComparisonId);
    Equal("height", diff.After.MeaningId);
    var semanticOnly = schema.WithContract(raw, new(unitId: "USD", calculationId: "calc-1", comparisonId: "cmp-2", meaningId: "price"));
    Equal(1, before.Compare(semanticOnly.ExportStructure(TypeId)).Count);
    var formatted = schema.WithFormat(raw, (value, culture) => value.ToString("F0", culture));
    Equal(0, before.Compare(formatted.ExportStructure(TypeId)).Count);
});

Run("定義JSONの未知の版・存在しない参照・壊れた辺を拒否", () =>
{
    var snapshot = StructureSchema.Define<Invoice>("invalid-snapshot", b =>
        b.Scalar("Raw", x => x.Raw, contract: new(comparisonId: "exact"))).ExportStructure(TypeId);
    var original = snapshot.ToJson();
    var wrongVersion = JsonNode.Parse(original)!;
    wrongVersion["version"] = 100;
    Throws<ArgumentException>(() => StructureDefinitionSnapshot.FromJson(wrongVersion.ToJsonString()));
    var unknownField = JsonNode.Parse(original)!;
    unknownField["semantics"]![0]!["reference"]!["fieldId"]!["value"] = "auto:member:Missing";
    Throws<ArgumentException>(() => StructureDefinitionSnapshot.FromJson(unknownField.ToJsonString()));
    var invalidGraph = JsonNode.Parse(original)!;
    invalidGraph["structure"]!["sources"]![0]!["nodes"]![0]!["children"]![0]!["target"] = 999;
    Throws<ArgumentException>(() => StructureDefinitionSnapshot.FromJson(invalidGraph.ToJsonString()));
    Throws<ArgumentException>(() => StructureDefinitionSnapshot.FromJson("null"));
    var other = StructureSchema.Define<Invoice>("other-id", b => b.Scalar("Raw", x => x.Raw)).ExportStructure(TypeId);
    Throws<ArgumentException>(() => snapshot.Compare(other));
});

Run("所属の異なるメタデータ・項目規則と重複型IDを拒否", () =>
{
    var first = StructureSchema.Define<Invoice>("owned", b => b.Scalar("Raw", x => x.Raw));
    var foreign = StructureSchema.Define<Invoice>("owned", b => b.Scalar("Raw", x => x.Raw));
    var foreignField = foreign.GetField<double>("Raw");
    Throws<ArgumentException>(() => first.GetFields(foreignField.Info).ToArray());
    Throws<ArgumentException>(() => first.WithComparer(foreignField, new RoundedDoubleComparer()));
    Throws<ArgumentException>(() => first.WithFormat(foreignField, (value, _) => value.ToString()));
    var mixed = StructureSchema.Define<Invoice>("types", b =>
    {
        b.Scalar("Raw", x => x.Raw);
        b.Scalar("Name", x => x.Name);
    });
    Throws<ArgumentException>(() => mixed.ExportStructure(_ => "same-type-id"));
});

Run("区切り文字を含むメンバーIDと実際の階層を区別", () =>
{
    var child = StructureSchema.Define<Invoice>("special-child", b =>
        b.Scalar("b", x => x.Other, contract: new(meaningId: "nested")));
    StructureField<Batch, double> slash = null!;
    var schema = StructureSchema.Define<Batch>("special-ids", b =>
    {
        slash = b.Scalar("a/b", x => x.Primary.Raw, contract: new(meaningId: "slash"));
        b.Group("a", x => x.Primary, child);
    });
    var nested = schema.GetField<double>("a", "b");
    var configured = schema.WithFormat(slash, (_, _) => "literal-slash").WithFormat(nested, (_, _) => "nested-field");
    var data = new Invoice("A", 1, 2);
    var text = configured.Read(new(data, [data])).RenderMarkdown(new() { Culture = invariant, UICulture = invariant });
    Assert(text.Contains("literal-slash", StringComparison.Ordinal) && text.Contains("nested-field", StringComparison.Ordinal),
        "異なる項目の規則を混同しないこと。");
    var snapshot = configured.ExportStructure(TypeId);
    Equal(0, snapshot.Compare(StructureDefinitionSnapshot.FromJson(snapshot.ToJson())).Count);
    Equal(2, configured.GetDescendants().Count(f => f.Contract?.MeaningId is "slash" or "nested"));
    var changed = configured.WithContract(nested, new(meaningId: "revised"));
    var diff = snapshot.Compare(changed.ExportStructure(TypeId)).Single();
    Equal(nested.Info.SchemaId, diff.SchemaId);
    Equal(configured.Id, diff.After!.ParentSchemaId);
});

Run("同じ派生系列の同名・同型でも別宣言の規則とメタデータを拒否", () =>
{
    var original = StructureSchema.Define<Invoice>("sibling-rules", b => b.Scalar("Raw", x => x.Raw));
    StructureField<Invoice, double> firstField = null!;
    var first = original.Extend(b => firstField = b.Scalar("Extra", x => x.Raw * 2));
    var second = original.Extend(b => b.Scalar("Extra", x => x.Raw * 3));
    Throws<ArgumentException>(() => second.WithComparer(firstField, new RoundedDoubleComparer()));
    Throws<ArgumentException>(() => second.WithFormat(firstField, (value, _) => value.ToString()));
    Throws<ArgumentException>(() => second.WithContract(firstField, new(meaningId: "wrong")));
    Throws<ArgumentException>(() => second.GetParent(firstField.Info));
    Throws<ArgumentException>(() => second.GetFields(first.GetFields().Single(f => f.MemberId == "Extra")).ToArray());

    var child = StructureSchema.Define<Invoice>("shared-child", b => b.Scalar("Raw", x => x.Raw));
    var root = StructureSchema.Define<Batch>("shared-host", _ => { });
    var left = root.Extend(b => b.Group("Placed", x => x.Primary, child));
    var right = root.Extend(b => b.Group("Placed", x => x.Rows[0], child));
    var leftLeaf = left.GetDescendants().Single(f => f.MemberId == "Raw");
    Throws<ArgumentException>(() => right.GetParent(leftLeaf));
    var leftHandleInfo = left.GetField<double>("Placed", "Raw").Info;
    Throws<ArgumentException>(() => right.GetParent(leftHandleInfo));
    Throws<ArgumentException>(() => right.GetFields(left.GetParent(leftHandleInfo)!).ToArray());
});

Console.WriteLine($"メタデータ受入テスト: {passed} 件成功、{failures.Count} 件失敗");
if (failures.Count > 0)
{
    foreach (var failure in failures) Console.Error.WriteLine(failure);
    return 1;
}
return 0;

void Run(string name, Action action)
{
    try { action(); passed++; Console.WriteLine($"PASS {name}"); }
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

static void Throws<TException>(Action action) where TException : Exception
{
    try { action(); }
    catch (TException) { return; }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static int Count(string text, string value)
{
    var count = 0;
    var offset = 0;
    while ((offset = text.IndexOf(value, offset, StringComparison.Ordinal)) >= 0) { count++; offset += value.Length; }
    return count;
}

static string TypeId(Type type) => type.FullName ?? type.Name;

[MethodImpl(MethodImplOptions.NoInlining)]
static (StructureFieldInfo Info, WeakReference UnrelatedState) DetachedMetadata(bool fromHandle)
{
    var unrelated = new object();
    var weak = new WeakReference(unrelated);
    StructureField<Invoice, double> raw = null!;
    var schema = StructureSchema.Define<Invoice>("detached-metadata", b =>
    {
        raw = b.Scalar("Raw", static x => x.Raw);
        b.Scalar("Other", x => { GC.KeepAlive(unrelated); return x.Other; });
    });
    var info = fromHandle ? raw.Info : schema.GetFields().Single(f => f.MemberId == "Raw");
    GC.KeepAlive(schema);
    return (info, weak);
}

sealed record Invoice(string Name, double Raw, double Other = 0);
sealed record Batch(Invoice Primary, IReadOnlyList<Invoice> Rows);
enum ReadingState { None, Valid }
sealed record NumericMetadata(double Number, double? Nullable, bool Flag, ReadingState State,
    StructureReportValue<double> Report, StructureReportValue<double?> NullableReport);
sealed record ReportInput(StructureReportValue<double>? Result);
sealed record ConcreteReportInput(StructureReportValue<double>.Value Result);
sealed record NullableReportInput(StructureReportValue<double?>? Result);
sealed record Tree(string Id, double Value, IReadOnlyList<Tree> Children);

sealed class RoundedDoubleComparer : IEqualityComparer<double>
{
    public bool Equals(double x, double y) => Math.Round(x, 1).Equals(Math.Round(y, 1));
    public int GetHashCode(double value) => Math.Round(value, 1).GetHashCode();
}

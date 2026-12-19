# 複数の一覧で計算項目を共有する

[English](bulk-pricing.md) ・ [ガイド一覧](README.ja.md)

見積書の部品と作業には、同じ型 `Charge` を使います。両方に ID 7 があり、部品だけが並べ替わります。部品 7 の小計と税込額、作業 7 の税込額を選んで、見積書の改訂前後を比較します。

| 選んだ項目 | 改訂前 | 改訂後 |
|---|---:|---:|
| 部品 7 の小計 | 200 | 300 |
| 部品 7 の税込額 | 220 | 330 |
| 作業 7 の税込額 | 550 | 1,100 |

一か所だけに追加するなら [`Extend`](extensions.ja.md)、`Charge` のある箇所すべてに同じ計算を追加するなら `ExtendAll` を使います。ここで選ぶのは「部品 → ID 7 の `Charge` → 小計と税込額」と「作業 → ID 7 の `Charge` → 税込額」です。小計と税込額を両方読んでも、変換は必要になった要素ごとに左右各 1 回です。

## 実行する

次の C# コードは[この版のパッケージを参照するコンソールアプリ](package-usage.ja.md)の `Program.cs` 全体です。リポジトリ内の[同じ例](../tests/ExtensionScopes/BulkPricing.cs)は次のコマンドで実行できます。

```sh
dotnet run --project tests/ExtensionScopes -c Release -f net10.0
```

```csharp
using Immutive.StructuralView;

BulkPricing.Check();

[GenerateStructureSchema("estimate")]
internal sealed record Estimate(Charge[] Parts, Charge[] Labor);

internal sealed record Charge([property: StructureSchemaKey] int Id, int Quantity, decimal UnitPrice);

[GenerateStructureSchema("prices")]
internal sealed record Prices(decimal Subtotal, decimal Total);

internal static class BulkPricing
{
    internal static void Check()
    {
        var calls = 0;
        Prices Calculate(Charge charge)
        {
            calls++;
            var subtotal = charge.Quantity * charge.UnitPrice;
            return new(subtotal, subtotal * 1.1m);
        }

        var estimate = Estimate.StructureSchema.ExtendAll(
            Prices.StructureSchema, (Charge c) => Calculate(c), out var prices);
        var subtotal = prices.Get(Prices.StructureFields.Subtotal);
        var total = prices.Get(Prices.StructureFields.Total);
        // The key is local to each list. Select parts and labor separately.
        // 同じキーでも、部品と作業は別々に選びます。
        var part = Estimate.StructureFields.Parts.ByKey(7);
        var labor = Estimate.StructureFields.Labor.ByKey(7);
        var selected = estimate.Select(part.Get(subtotal), part.Get(total), labor.Get(total));

        var before = new Estimate([new(7, 2, 100m), new(8, 1, 80m)], [new(7, 1, 500m)]);
        var after = new Estimate([new(8, 1, 80m), new(7, 3, 100m)], [new(7, 2, 500m)]);
        var comparison = estimate.RestoreSelection(selected.SaveSelection()).Compare(before, after);
        if (calls != 0) throw new Exception("選択時に計算しました。");
        // Enumerating changes converts ID 7 once per list on each side.
        // 変更を列挙したときに、各一覧の ID 7 を改訂前後で 1 回ずつ変換します。
        var changes = comparison.Changes.ToArray();
        if (calls != 4 || changes.Length != 3
            || !changes.Any(c => c is { Before.Value: 200m, After.Value: 300m })
            || !changes.Any(c => c is { Before.Value: 220m, After.Value: 330m })
            || !changes.Any(c => c is { Before.Value: 550m, After.Value: 1100m }))
            throw new Exception("部品と作業の計算結果が一致しません。");
        Console.WriteLine("部品と作業の同じ ID を別々に計算し、変更 3 件、変換 4 回を確認しました。");

        var shared = Estimate.StructureFields.Parts.Source.Element;
        var byDefinition = Estimate.StructureSchema.ExtendShared(
            shared, Prices.StructureSchema, Calculate, out var sharedPrices);
        var gross = sharedPrices.Get(Prices.StructureFields.Total);
        var amounts = byDefinition.Select(part.Get(gross), labor.Get(gross));
        if (!amounts.Read(after).Values.Select(v => (decimal)v.Value!).SequenceEqual([330m, 1100m]))
            throw new Exception("定義を共有する部品と作業の税込額が一致しません。");
    }
}
```

## どこに計算を追加するか

- `ExtendAll` は元の宣言型が `Charge` のすべての配置を対象にします。入力変換の引数に `Charge` を明記すると対象の型が決まります。
- `ExtendShared` は渡した定義を使う配置だけを対象にします。この例では生成器が部品と作業で同じ定義を使います。[配送先と請求先だけが住所の定義を共有する例](../tests/ExtensionScopes/BulkViews.cs)では、同じ型で別に定義した登録住所は対象外です。
- どちらも自己参照先を含めて追加します。計算モデルの直下には一つ以上の単一値を定義します。子グループや繰り返しを含めたい場合は、[追加先を指定する `Extend`](extensions.ja.md) を使います。

計算モデルのスキーマ ID は追加の ID です。計算モデルの項目に[固定 ID](stable-ids.ja.md)がある場合、複数の配置に同じ ID を割り当てられないため一括追加を拒否します。追加先に同名の項目がある場合や、同じ ID の追加が既にある場合は定義時に拒否します。計算モデルで宣言した表示名、書式、比較規則、単位や計算規則の ID は追加先で共通です。選択では `prices.Get` で計算モデルの項目を指定し、`part.Get` や `labor.Get` で対象を決めます。保存後にアプリを再起動したら、[同じ定義と入力変換を登録してから選択を復元します](restart.ja.md)。

## いつ計算するか

最初の比較では、改訂前と改訂後でそれぞれ部品 7 と作業 7 を変換するため、変換は合計 4 回です。同じ部品の小計と税込額は変換結果を共有します。部品 8 は変換しません。キーの照合は選択していない部品にも必要です。後半の `Read` は別の評価です。

[同じ入力の共有と変換失敗の検査](../tests/ExtensionScopes/BulkViews.cs)のように、同じ入力インスタンスを複数の位置に置いた場合も変換は位置ごとです。変換が例外を投げた場合は、その位置のほかの項目も同じ失敗を返します。親が null なら変換を呼びません。変換が null を返すと `InvalidOperationException` になります。入力、キー、計算モデルの値は結果を使い終えるまで不変にしてください。例の `calls` は回数の確認用で、計算値には使いません。

## 個別の追加と比較する

[計測例](../tests/ExtensionScopes/Measurements.cs)は、部品 256 件のうち 16 件の数量を変更し、小計と税込額の差を合計します。個別の `Extend`、宣言型の `ExtendAll`、共有定義の `ExtendShared` に同じ計算モデルとデータを渡します。

```sh
dotnet run --project tests/ExtensionScopes -c Release -f net10.0 -- --measure-bulk
dotnet run --project tests/ExtensionScopes -c Release -f net11.0 -- --measure-bulk
```

`one256` は ID 1 だけ、`all256` は全件を選びます。合計の差は 210 と 3,360 です。変更前後でキー取得はどちらも 512 回、変換はそれぞれ 2 回と 512 回です。合計と呼び出し回数を検査してから、ウォームアップ後の 13 標本の中央値を出力します。時間と割り当て量は同じ実行環境で比較してください。

価格の取得に時間がかかる場合は、[取得した値をどこで共有するか](views.ja.md)を決めます。

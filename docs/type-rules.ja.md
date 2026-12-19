# 既存の型に合わせて読み方と比較方法を決める

[English](type-rules.md) ・ [ガイド一覧](README.ja.md)

Reflection の `StructureSchema.From<T>(id, configure)` で既存のモデルに規則を指定できます。[仕入価格の更新を試す](https://immutive.github.io/StructuralView/ja/playground/?workflow=import)

## 宣言型の既定とメンバーごとの例外

| 決めたいこと | 指定例 |
|---|---|
| 単一値かグループか | `AsScalar()` で `Money` を一つの値にする |
| 二つの価格が等しいか | `Equality(cents, "cent/v1")` でセント単位の規則を指定する |
| どの要素を対応付けるか | 価格の比較規則とは独立にキーを選ぶ |
| 何桁見せるか | 表示書式で指定する |
| 価格未着を許すか | 通常の数値型と取り得る状態を決める |

仕入額は端数まで監査し、販売額はセント単位で比べます。どちらも `Money` 型のまま取得します。[コンソールアプリ](package-usage.ja.md)の `Program.cs` に貼り付けてください。

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Immutive.StructuralView;

static decimal Cent(Money price) =>
    Math.Round(price.Amount, 2, MidpointRounding.AwayFromZero);

// Round for both equality and hashing so equal prices have equal hashes.
// 等価な価格が同じハッシュ値になるよう、両方でセント単位に丸めます。
var cents = EqualityComparer<Money>.Create(
    (a, b) => Cent(a) == Cent(b), price => Cent(price).GetHashCode());

var audit = StructureSchema.From<Quote>("quote", rules =>
{
    rules.For<Money>().AsScalar().Equality(cents, "cent/v1");
    var quote = rules.For<Quote>();
    quote.Member(x => x.Purchase).Equality(EqualityComparer<Money>.Default, "exact/v1");
    quote.Member(x => x.Reference).Include();
    quote.Member(x => x.Comment).Ignore();
});

var before = new Quote(new(100.001m), new(100.001m), "Q7", "下書き");
var after = new Quote(new(100.002m), new(100.002m), "Q7", "確定");
var purchase = audit.GetField(x => x.Purchase);
var sale = audit.GetField(x => x.Sale);
var change = audit.Compare(before, after).Changes.Single();
Console.WriteLine(change.Path[0].MemberId);  // purchase

var strict = audit.WithComparer(sale, EqualityComparer<Money>.Default, "exact/v1");
Console.WriteLine(strict.Select(purchase, sale).Compare(before, after).Changes.Count());  // 2
Console.WriteLine(audit.Compare(before, after).Changes.Count());                         // 1

readonly record struct Money(decimal Amount);
sealed record Quote(
    [property: StructureSchemaMemberId("purchase")] Money Purchase,
    Money Sale,
    [property: StructureSchemaIgnore] string Reference,
    string Comment);
```

`Cent` で丸めると 100.001 も 100.002 も 100.00 なので、変更は `purchase` だけです。販売額の端数も比べる `strict` では 2 件、元の `audit` では 1 件です。

`For<Money>()` は宣言型が `Money` の全項目に適用します。`Member` と `GetField` は型変換を挟まずに直接のメンバーを選びます。`GetField` はモデルに宣言した ID を使います。

その場で比較するなら `Equality(cents)` でも指定できます。[保存した定義を照合](restart.ja.md)する場合は例のように規則 ID を付け、意味を変えたら ID も更新します。同じ ID で関数の内容だけ変えても検出できません。

### どの規則を優先するか

`AsScalar()` と `AsStructure()` のどちらを使うかは、次の順に最初に見つかった指定で決まります。

1. `Member` またはその `Elements`
2. メンバーの `[StructureSchemaScalar]`・`[StructureSchemaStructure]`
3. `For<T>()`
4. 型に付けた同じ属性
5. 型の既定の構造

一覧と各要素は別々に設定します。型の属性は要素にも適用します。単一値は子を持ちません。展開した位置では型の単一値用比較器を使いません。同じ位置の規則が矛盾する場合や `int` を展開する指定は、入力を読む前に拒否します。

- `Include()` で `[StructureSchemaIgnore]` を解除します。`Ignore()` で除いた項目は選択できません。照合キーなら照合には使います。
- 生成ではルートにオブジェクトを使い、属性で構造を指定します。手書きでは `Scalar`、`Group`、`Repeat` で指定します。
- どの定義でも `WithComparer` と `WithFormat` は `Select` の前に適用します。元の定義と項目の `Info` は変わりません。

## 一覧によって照合や要素の読み方を変える

**同じ商品か。** [仕入先の一覧を取り込む例](../examples/Workflows/Import.cs)では、商品一覧を `KeyMember` で商品コードごとに、地域別の一覧を `KeyBy` で商品コードと地域の組ごとに照合します。[キーは一意で安定した非 null の値](keys.ja.md)にします。

**表記は変わったか。** 対応が取れた商品のコードを `Equality` で比べます。[`tea` から `TEA` に変える検査](../tests/TypedPricing/MatchingRules.cs)で違いを確認できます。

| キーでの大文字・小文字 | 値での大文字・小文字 | 結果 |
|---|---|---|
| 区別する | 区別しない | 商品を 1 件削除し、別の商品を 1 件追加 |
| 区別しない | 区別する | 同じ商品のコードが変更 |
| 区別しない | 区別しない | 変更なし |

例の `Details<T>` は `ImmutableArray<T>` から要素型を推論します。`Elements<T>()` で要素型を間違えると、定義時にエラーになります。辞書と集合は固有の照合規則を使います。入力と規則は不変に保ちます。

### 1 セットか、2 サービスか

配送会社が「追跡＋冷蔵」をセットで販売するとき、確認する対象に応じてキーを選びます。

| 確認したいこと | 選ぶキー | もう一方のキーを選ぶと |
|---|---|---|
| 商品の集合 `Set` にセットがあるか | `Both` | セットだけを販売する場合は `Track` が欠損 |
| 配送指定 `Flags` に追跡が含まれるか | `Track` | 各ビットが個別のキーなので `Both` が欠損 |

[表の欠損を確かめるコード](../tests/TypedPricing/MatchingRules.cs) ・ [別の配送指定を試す](https://immutive.github.io/StructuralView/ja/playground/?workflow=inventory)

## 独自の状態型のまま比較・表示する

次の `Program.cs` では、見た目が同じ金額と代替文字を比べます。

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Immutive.StructuralView;

var source = StructureSchema.From<Quote>("prices", r => r.For<Rate>().AsScalar());
var price = source.GetField(x => x.Price);
var prices = source
    .WithVariant(price, x => (x.Status == Status.Amount, x.Amount))
    .WithVariantComparer(price, EqualityComparer<decimal>.Default,
        EqualityComparer<Rate>.Default, "amount-or-status/v1")
    .WithVariantFormat<Rate, decimal>(price,
        (amount, culture) => amount.ToString("F2", culture),
        (other, _) => other.Code);

var info = prices.GetField(x => x.Price).Info;
Console.WriteLine(info.ValueType == typeof(Rate));     // True
Console.WriteLine(info.BasicType == typeof(decimal));  // True
Console.WriteLine(info.IsNumeric);                     // True

var before = new Quote(new(Status.Amount, 100m));
var after = new Quote(new(Status.Text, Code: "100.00"));
var comparison = prices.Select(price).Compare(before, after);
var display = comparison.ForDisplay(new StructureStyle { Culture = CultureInfo.InvariantCulture });
Console.WriteLine(display.Before.Values.Single().Text);  // 100.00
Console.WriteLine(display.After.Values.Single().Text);   // 100.00
Console.WriteLine(comparison.Changes.Single().Kind);     // Modified

enum Status { Amount, Text, Pending, Error }
sealed record Rate(Status Status, decimal Amount = 0m, string? Code = null);
sealed record Quote(Rate Price);
```

どちらも表示は `100.00` です。金額から代替文字に状態が変わったので `Modified` になります。

- `WithVariant` は通常値を抽出します。`Read`、選択、比較では元の `Rate` を保持します。格納値が null なら抽出を省きます。基本型が null を許す場合は `(true, null)` で通常値の null を表します。[StructureReportValue](price-recovery.ja.md) には抽出規則があります。
- `WithVariantComparer` は通常値どうしなら基本型、その他の状態どうしなら元の型で比べます。通常値と別の状態は必ず区別します。書式は `WithVariantFormat` で個別に設定します。
- 保存した選択に関数は含まれません。復元前に規則を組み立てます。[定義](restart.ja.md)は `Equality` で明示した比較 ID とキーの照合 ID を分けて記録します。
- `WithContract` は省略した比較 ID を保持し、ほかの ID を置き換えます。`WithComparer` と `WithVariantComparer` では省略した ID が消えます。[ID と比較結果の検査](restart.ja.md#更新時に規則と項目-id-を点検する)

## 実行して確認する

[型とメンバーの規則](../tests/TypedPricing/TypeRules.cs)と[独自の状態型](../tests/TypedPricing/StatefulPrices.cs)をまとめて検証できます。

```sh
dotnet run --project tests/TypedPricing -c Release -f net10.0
dotnet run --project tests/TypedPricing -c Release -f net11.0
```

価格が回復したのか新たなエラーなのかを判断するには[変更前後の状態を調べます](price-recovery.ja.md)。

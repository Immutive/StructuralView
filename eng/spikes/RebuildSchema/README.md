# 注文画面で利用者ごとの設定を復元する

担当者は明細番号 7 の税率 10% を、商品担当者は商品番号 32 の税率 8% を使います。アプリを開き直したときに、その人が選んだ項目と照合方法を復元します。

```csharp
var reports = new OptionB();
var first = reports.Save("line-v1", key: 7, percent: 10);
var second = reports.Save("product-v1", key: 32, percent: 8);

// アプリは利用者ごとに JSON を保存し、本人の設定を読み込む
var schema = new OptionB().Restore(first);
var tax = schema.Read(before).Values.Single().Value;
var change = schema.Compare(before, after).Changes.Single();
```

## スキーマを保存する必要があるか

| アプリで変わるもの | 必要なもの |
|---|---|
| 画面で選ぶ項目や明細番号 | スキーマをアプリで用意し、`SaveSelection` と `RestoreSelection` を使う |
| 税率などの計算条件 | 入力ごとの条件として渡せる。計算項目の定義は固定 |
| 設定画面で追加した計算項目、照合方法、適用順 | 追加した項目を再構築する情報。A はアプリが管理、B は共通機能を利用 |

同じ税額項目を使い、税率だけが違う場合は次の例で足ります。金額 100 に対し、税率 8 と 10 の差を 8 → 10 として検出します。税率はアプリが管理する入力で、選択データに含めません。

```csharp
var fixedSchema = StructureSchema.Define<AmountWithRate>("fixed-tax", b =>
    b.Scalar("Tax", x => x.Amount * x.Percent / 100m));
var taxOnly = fixedSchema.Select(fixedSchema.Field<decimal>("Tax"));
var savedFields = taxOnly.SaveSelection();
var result = fixedSchema.RestoreSelection(savedFields).Compare(new(100m, 8), new(100m, 10));
```

## アプリが用意する処理

[A](OptionA.cs) はアプリが設定の保存・検査・復元まで実装します。[B](OptionB.cs) では[共通の処理](SchemaStore.cs) に、元のスキーマと追加できる計算を登録します。型付きの登録を使うので、税率に文字列を渡すとコンパイルできません。

```csharp
var store = new SchemaStore<Order>(Orders.TypeId);
store.Source("line-v1", () => Orders.Source("line-v1"));
store.Source("product-v1", () => Orders.Source("product-v1"));
var tax = store.Register<int>("tax-v1", (s, rate) => Orders.AddTax(s, rate, buggy: false));
var json = store.Save("line-v1", s => Orders.SelectTax(s, 7), tax(10));
var restored = store.Restore(json);
```

どちらも[注文固有の処理](Orders.cs) は同じです。アプリが照合キー、税率の範囲、式、型と規則の ID、選択項目を決めます。税率も計算規則 ID に含めて、保存済みの定義と引数のずれを検出します。設定にある ID はアプリが登録した処理だけを呼び出します。

## 同じ入力と JSON で比較した結果

[実行例](Program.cs) は保存した JSON の一致も検査します。両案とも .NET 10 と 11 で同じ結果でした。

| 確認したこと | A と B の結果 |
|---|---|
| 明細を並べ替えて金額を変更 | 明細 7 は 10 円 → 15 円、商品 32 は 48 円 → 64 円。各 1 件の差分 |
| 未知の版・ID、照合規則の変更、引数の型・範囲・税率の変更、重複、別の選択の混入、型名・関数の追加指定 | 各案 11 件を拒否。注文の読み取りは 0 回 |
| 同じ計算 ID のまま誤って税額を倍にした | 復元は成功。期待値 10 円に対して 20 円になり、アプリ側の値のテストで検出 |

```sh
dotnet run --project eng/spikes/RebuildSchema -c Release -f net10.0
dotnet run --project eng/spikes/RebuildSchema -c Release -f net11.0
```

## どちらを選ぶか

空行を除く行数で、注文の処理は共通 39 行、保存と復元のアプリ側の実装は A が 45 行、B が 15 行です。合計は **84 行から 54 行** に減りました。B にはさらに共通処理 56 行が必要で、全体は 110 行です。テストは含めていません。

同じ注文画面で利用者が増えるだけなら A もそのまま使えます。異なるモデルやアプリで同じ保存・検査手順を使いたい場合は B が有力です。今回の B は試作です。同じ規則の複数適用を拒否し、定義変更は全件拒否します。許容する変更、設定の移行、エラーの伝え方は公開前に決める必要があります。利用者の認可と保存データの改ざん対策はアプリが担います。

## 別の入力型で送料を復元する

[配送の例](Shipping.cs) では同じ `SchemaStore<T>` を変更せず、入力を `Parcel`、規則の引数を地域別の基本料と重量単価を持つ `Tariff` に替えました。

```csharp
var json = new Shipping().Save(new(Local: 300, Remote: 550, PerKilogram: 50));
var schema = new Shipping().Restore(json);
var change = schema.Compare(new("local", 2), new("remote", 3)).Changes.Single();
```

復元後は近距離 2 kg の送料が 400 円、遠距離 3 kg が 700 円で、差分は 1 件でした。保存と検査の処理は共用でき、料金の計算・検証と項目の選択は配送アプリが定義します。この例は B の再利用を確認したもので、上の行数比較は注文の例だけが対象です。

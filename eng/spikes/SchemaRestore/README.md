# 注文アプリを再起動して明細 7 の税額を比較する

利用者は照合方法と税率を指定し、明細 7 の税額だけを選びます。アプリを起動し直しても、明細を並べ替えた注文から同じ税額と差分が得られるかを試しました。

## 何を保存するか

| 用途 | 保存するもの | 復元時に必要なもの |
|---|---|---|
| 同じ項目を再び選ぶ | `SaveSelection()` の結果 | 計算項目と照合規則を用意したスキーマ |
| 項目の型や計算規則の変更を知る | `ExportStructure(typeId).ToJson()` の結果 | 現在の定義と比較する処理 |
| 動的な項目も作り直す | 上の 2 点と、アプリの設定の版、照合規則 ID、計算規則 ID、税率 | ID に対応する型付きの処理を持つアプリ |

[注文アプリのコード](OrderReport.cs) は新たに `StructureSchema.From<Order>` を呼び、`WithKey`、`Extend` の順に適用します。保存時と定義が一致したら `RestoreSelection` を呼びます。計算規則の ID には税率も含めます。

```csharp
var report = new OrderReport(1, "line-v1", [new("tax-v1", 10)]);
var schema = report.Build();
var lines = schema.Repeat<Line>(nameof(Order.Lines));
var selected = schema.Select(lines.ByKey(7).Get(lines.Element.Field<decimal>("Tax")));
var json = SavedReport.Save(report, selected).ToJson();

// 新しいアプリで設定を読み込む
var restored = SavedReport.Restore(json);
var before = new Order(new(7, 31, 100m), new(8, 32, 600m));
var after = new Order(new(8, 32, 800m), new(7, 31, 150m));
var tax = restored.Read(before).Values.Single().Value;
var change = restored.Compare(before, after).Changes.Single();
```

## 実行結果

リポジトリのルートで [実行例](Program.cs) を確認できます。.NET 10 と 11 で同じ結果でした。

```sh
dotnet run --project eng/spikes/SchemaRestore -c Release -f net10.0
dotnet run --project eng/spikes/SchemaRestore -c Release -f net11.0
```

別のプロセスへの引き継ぎも確認しました。次のコマンドでは .NET 10 で作った JSON を .NET 11 で復元します。逆方向でも同じ結果でした。

```sh
cd eng/spikes/SchemaRestore/bin/Release
dotnet net10.0/SchemaRestore.dll save | dotnet net11.0/SchemaRestore.dll restore
```

| 条件 | 結果 |
|---|---|
| 明細 7 の金額が 100 円から 150 円に変わり、並び順も変化 | 保存前と復元後とも税額 10 円、差分は 10 円から 15 円への変更 1 件 |
| 計算項目が存在しない | 選択の復元を拒否。定義比較でも削除を検出 |
| 税額の型が `int` から `decimal` に変化 | 選択だけなら復元できる。定義比較を加えると拒否 |
| 未知の版や ID、規則や税率の変更、範囲外の税率、重複、型名や関数の追加指定 | 注文の読み取り 0 回で拒否 |
| 同じ ID のまま税率を誤って 2 倍に実装 | 定義の差分は 0 件。期待値 10 円に対し 20 円になり、値のテストで検出 |

## 採用案

**当面はアプリで設定を管理する案を推奨します。** 既存の公開 API で実現でき、アプリごとに使える計算や許容する定義変更を決められます。複数のアプリで共通化する場合は、ライブラリに保存データの組み立てと検証順を任せる案もあります。重複実装を減らせる一方、保存形式の互換性やエラー処理を公開契約として維持する必要があります。

どちらも関数本体の保存や、設定に書かれた型名の読み込みは不要です。計算式の変更時には ID を更新し、アプリで期待値を検査します。定義比較では保存データ全体の改ざんを判別できません。

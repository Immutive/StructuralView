# 注文の照合と表示を属性名で区別する

[この例](Program.cs)の明細は、C# で `UnitPrice` と書き、設定に使う ID を `price` に固定し、日本語では「単価」と表示する。明細の並べ替えは ID で追う。原価は比較に含めない。

```csharp
[GenerateStructureSchema("orders")]
public sealed record Order(IReadOnlyList<Line> Lines);

public sealed record Line(
    [property: StructureSchemaKey] int Id,
    [property: StructureSchemaMemberId("price"), StructureDisplayName("単価")] decimal UnitPrice)
{
    [StructureSchemaIgnore] public decimal InternalCost => throw new Exception("Internal cost must not be read.");
}
```

| 何を指定するか | 指定した値 | 実際の参照例 |
|---|---|---|
| 注文の定義全体 | `orders` | `Order.StructureSchema.Id` |
| 同じ親の下で使う項目の名前 | `price` | `field.MemberId` |
| 経路を含む項目の ID | 親から構成 | `field.Id` は `auto:m:Lines/e/m:price` |
| 一覧の中のどの明細か | `Id` が 7 | `Order.StructureFields.Lines.ByKey(7).UnitPrice` |
| 利用者に見せる名前 | 単価 | `field.GetDisplayName(ja)` |

## 検証したこと

[4a9288b](https://github.com/Immutive/StructuralView/commit/4a9288b) の属性名で同じ注文を定義し、`Select(...).SaveSelection()` の [選択](selection.json) と `ExportStructure(t => t.Name).ToJson()` の [定義](definition.json) を保存した。型名はこの例の Int32 と Decimal に限って使う。

試作では生成器、Reflection、診断と利用側も含め 22 ファイルで 3 つの名前を変更。古い属性名は残していない。両経路でこのファイルを読み込むと定義の差は 0 件。元の選択を復元して再保存しても同じ JSON になった。明細 7 と 8 を並べ替えて両方の金額を変えたが、選択した `$.Lines[7].price` の 100 → 50 だけを検出した。原価の取得は 0 回。

```sh
dotnet run --project eng/spikes/SchemaAttributes -c Release -f net10.0
dotnet run --project eng/spikes/SchemaAttributes -c Release -f net11.0
```

## 選択肢

| 案 | 利点 | 費用 |
|---|---|---|
| `StructureSchemaKey`、`StructureSchemaMemberId`、`StructureSchemaIgnore` | スキーマと表示を補完候補から区別できる。MemberId と Field の Id の違いを表せる | 属性名が長い。3 つとも書き換えて再ビルド |
| `StructureKey`、`StructureMemberId`、`StructureIgnore` | 短い。ID の曖昧さを 1 か所の改名で解消 | 定義用の属性が補完で一つのまとまりにならない |
| 今の `StructureKey`、`StructureId`、`StructureIgnore` | 変更不要 | StructureId が定義全体、メンバー、経路を含む項目のどれかを名前から判断しにくい |

試作は先頭の案。定義を生成する指示はどの案も `GenerateStructureSchema` のまま。既存の保存データとの照合はこの注文の例について検証した。バイナリ互換性はないため、改名する場合は属性を指定したアセンブリを再ビルドする。

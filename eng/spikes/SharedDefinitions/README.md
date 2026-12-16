# 同じ住所定義を複数の場所で使う

[課題 #63](https://github.com/Immutive/StructuralView/issues/63) の調査用です。[実行例](Program.cs) は公開 API だけを使い、現在の結果を検査します。リポジトリのルートから実行します。

```sh
dotnet run --project eng/spikes/SharedDefinitions -c Release -f net10.0
dotnet run --project eng/spikes/SharedDefinitions -c Release -f net11.0
```

両方で「検証完了」と表示されました。以下はこの版の観測結果です。

## 一方だけ変える場合と、同じ変更を複数の場所で使う場合

- 配送先と請求先を持つ注文を生成・手書き・Reflection で定義しました。配送先だけに `Transform` で項目を足し、書式と比較規則も個別に設定できます。両方の都市名を Paris から PARIS に変えると、差分は請求先だけです。比較結果の左右と表示を再利用しても、都市名の取得は左右それぞれの各配置で 1 回です。
- 先に `Extend` した一つの定義を配送先と請求先に置くと、追加項目は両方に現れます。同じ入力オブジェクトを渡しても都市名の取得は合計 2 回です。同じ型・同じスキーマ ID の別定義を使った登録住所には追加されません。
- 登録住所にも追加するには、その繰り返しを明示して `Transform` しました。変換関数から別の定義をそのまま返すと `ArgumentException` になります。既存のスキーマ内で、型全体や共有定義を指定して一括変更する公開操作は確認できませんでした。

## 派生した定義を子に使う

生成・手書き・Reflection の各定義を手書きの親に置きました。各方式で結果が一致しました。

| 子として渡した定義 | Group | Repeat（位置・キーの両方） |
|---|---|---|
| 元の定義 | 可 | 可 |
| `Extend` で項目を追加 | 可 | 可 |
| `Transform` で地域から国を除外 | 可 | 可 |
| `Extend("extra", …)` で独立した ID を指定 | NotSupportedException | NotSupportedException |
| `MapSource` で宛名から住所を取得 | NotSupportedException | NotSupportedException |
| `Select` 済み | InvalidOperationException | InvalidOperationException |

独立 ID 付きの拡張と入力変換は単独で使えます。子に置けた定義では元の項目を選べ、派生時の書式も残りました。キー 7 と 8 を入れ替えて 7 の都市名を変えると、一覧の並べ替えと 7 の変更が各 1 件です。7 だけを選ぶと両方のキーを 1 回ずつ取得し、都市名は 7 だけを取得しました。

## 再帰する定義

- キー付きの子を持つ部品に `Extend` で計算項目を足すと、生成と手書きの `RepeatSelf` では親と子に現れ、Reflection では親だけに現れました。
- 3 方式とも、キーを指定した子の取得が可能です。自己参照する枝への `Transform` は変換関数を呼ぶ前に拒否します。上限なしの子孫探索や、実際に循環する入力の評価も拒否します。
- 相互再帰は Reflection で有限の入力を取得でき、`Without` は拒否されました。[生成器のテスト](../../../tests/StructuralView.GeneratorTests/Program.cs) では相互再帰の診断 `SVGEN002` を確認できます。

### 孫部品の数量だけが変わった場合

`CostAtEachLevel` は、部品 1 の下に子部品 2、その下に孫部品 3 を置きます。キーは固定し、親の数量は 1、子の数量は 2、孫の数量だけを 3 から 5 に変更します。単価は 100 円です。

```csharp
var inline = source.Extend(b => b.Scalar("Cost", x => x.Quantity * 100));
```

| 追加方法 | 生成 | 手書きの `RepeatSelf` | Reflection |
|---|---|---|---|
| `Extend(…)` | 親 100、子 200、孫 300 | 親 100、子 200、孫 300 | 親 100 |
| `Extend("quote", …)` | 親 100 | 親 100 | 親 100 |
| `Extend(children, "quote", …)` | 子 200 | 子 200 | 子 200 |

金額の定義の件数と、実際に読めた金額の件数は一致しました。孫まで金額がある場合だけ、金額の変更が 300 → 500 の 1 件になります。孫だけをキーで選択し、選択を保存・復元した場合も同じ位置に変更が出ます。Reflection の通常の拡張では孫の金額を選ぼうとすると `ArgumentException` になります。元の数量の変更は金額の件数に含めません。

通常の拡張をした部品は、別の定義の `Group` に組み込んでも金額の件数が維持されます。追加 ID を付けた 2 通りはどちらも、この配置で `NotSupportedException` になります。元の部品定義に金額は追加されません。

ここでは現在の挙動を検証しました。自己参照に対する追加の既定範囲は [#63](https://github.com/Immutive/StructuralView/issues/63) で検討します。

### 孫の階層だけに追加し、その中から 1 件を選ぶ

`CostForGrandchildren` では、部品 1 の子が 2、孫が 3 と 5、ひ孫が 4 です。各部品は同じ型です。次の二つの指定を分けて検証します。

1. **追加先**　`children.All().Repeat(nested)` を `Extend` に渡すと、孫 3 と 5 の金額は 300 円と 600 円です。親・子・ひ孫に金額は付きません。外側の指定を `ByKey(2)` に絞ると、定義の構築時に拒否されます。
2. **比較対象**　`children.ByKey(2).Repeat(nested).ByKey(3).Get(cost)` を `Select` に渡します。選択を保存・復元して、孫 3 の 300 → 500 円の変更を 1 件だけ取得します。

生成・手書き・Reflection で同じ結果です。すべての部品に金額を追加する場合や、複数の場所で同じ定義を共有している対象だけに一括追加する場合とは、追加先の決め方が異なります。

# 変更を型付きで列挙すると処理時間はどう変わるか

注文の単価と数量を比較し、変更前後の値を集計する実験です。公開 API は変更しません。リポジトリのルートで実行します。

```sh
dotnet run --project eng/spikes/ChangeEnumeration -c Release
```

計測せずに全方式の結果を照合するには、コマンドの末尾に `-- --check` を付けます。

## 結果の読み方

| 出力の `method` | 処理 |
|---|---|
| `visit` | `VisitChanges` で値を受け取る |
| `compare` | 比較のたびに `Compare(...).Changes` を `foreach` で読み、値を取り出す |
| `adapt` | 同じ比較結果を `yield return` で `IEnumerable<LineChange>` に変換して読む |
| `adapt-class` | 同じ比較結果を `IEnumerable<ChangeCase>` に変換し、型パターンで値を取り出す |
| `cached`、`cached-adapt`、`cached-adapt-class` | 最後まで列挙済みの同じ `Changes` を、そのまま、または構造体・クラスに変換しながら読み直す |
| `direct-push` | 対応付け済みの明細を直接比較し、変更前後の値を通知する |
| `direct-push-union` | 同じ直接比較で、値を判別共用体 `LineChange` に入れて通知する |
| `direct-yield-union` | 同じ直接比較で `LineChange` を `yield return` し、`foreach` で読む |
| `direct-yield-class` | 同じ直接比較で `ChangeCase` の派生クラスを `yield return` し、`foreach` で読む |

`compare` と `adapt`、`adapt-class` の差には型の変換と列挙が含まれます。いずれも比較中にノードや変更の情報を作り、取得済みの結果を保存します。再利用する場合は `cached` で始まる 3 方式を比べます。

`direct-push` と `direct-push-union` で値の渡し方を、`direct-push-union` と `direct-yield-union` で列挙による影響を調べます。`direct-yield-union` と `direct-yield-class` では、同じ値を構造体とクラスで渡したときの時間や割り当て量を比べます。これら 4 方式ではキー照合、経路の生成、構造変更の検出、結果の保存を省きます。ライブラリ全体を変更したときの性能は、この対照実験だけでは分かりません。

## 入力と計測条件

- キーが同じ順に並ぶ 512 明細で単価と数量を比較します。単価だけを 0 行、8 行（32 行目から 64 行ごと）、512 行で 0.50 ずつ上げます。`all` は全件、`first` は最初の変更で停止します。変更がなければ両方とも最後まで調べます。
- 計測前に件数、種類、順序、変更前後の値を反映した検査値を照合します。別の入力で数量変更、割引の `null` への変更と `null` からの変更、追加、削除、並べ替えも確認します。
- `LineChange` は種類を示すタグを持つ読み取り専用構造体です。`ChangeCase` は派生クラスを内部に限定した抽象クラスで、変更のたびに `Modified<decimal>` などのインスタンスを 1 個作ります。どちらもこの注文専用で、単価、数量、割引を宣言型で区別します。同じ型の複数の項目や任意の経路を扱う汎用 API は対象外です。
- 段階的コンパイルを無効にし、ウォームアップで反復数を決めます。方式の実行順をずらしながら 9 標本を採ります。`median_us` は 1 回当たりの経過時間の中央値（マイクロ秒）、`B/op` は同じスレッドで割り当てた 1 回当たりのバイト数の中央値です。入力とビューの作成は計測に含めません。

## 呼び出し側が受け取るもの

集計や早期停止に使う `VisitChanges` では、型ごとの値がその場で受け手に渡ります。受け手が false を返すと走査が終わります。比較結果を後で読み直したい場合は `Compare` で取得した `Changes` を使います。

この試作では次のように、単価の変更にだけ型パターンで一致させることができます。型によって単価を特定できるのは、この例で decimal の項目が一つだけだからです。

```csharp
foreach (var change in ChangeCase.Adapt(view.Compare(before, after).Changes))
{
    if (change is ChangeCase.Modified<decimal> price)
        Console.WriteLine($"{price.Before} → {price.After}");
}
```

[型パターンで使えるクラス](ChangeCase.cs) は値型の変更ごとにもオブジェクトを作ります。[種別を保持する構造体](LineChange.cs) は変更ごとのヒープ割り当てを避けられます。種別の確認が必要で、受け渡すデータ量が増えます。いずれも未知の型を網羅する汎用的な直和型ではありません。

[検証する問いと結果](https://github.com/Immutive/StructuralView/issues/9)

# Editing spike (#171, P0–P5)

This branch exercises an internal prototype. No package is published. The test driver compiles
[the shared order](../../tests/OrderExample/Order.cs) and the spike sources in memory using
the real StructuralView generator. The dedicated consumers opt in with a conditional attribute.
The regular selection API is also compiled and executed without the editing runtime.

```sh
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net10.0
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net11.0
```

## 検証対象

- P0 [既存の注文選択](Baseline.cs)の生成文字数と結果を記録する。手書き画面との比較手順は明細 7 の単価と数量を変更し、明細 8 の後に移動、取消、再編集、小計と差分を確認する。画面での実測は P4 以降。
- P1 [手書きの再構築](Manual.cs)で、未変更と null、既定値、参照共有、部分取消、空ノードの削除を確認する。
- P2 [範囲型と非公開状態を持つ型](Models.cs)でコンストラクタと Factory を使い分ける。[誤った代入](Rejected.cs)と[曖昧なコンストラクタ](Ambiguous.cs)はコンパイル診断を検査するための負例。
- P3 [実行例](Examples.cs)では、注文の明細と ImmutableArray の行を移動・編集し、元のモデルと未変更行の参照を確認する。変更した繰り返しごとに Build で結果配列を一度確保する。

## 設計と範囲

[Runtime.cs](Runtime.cs) の Cursor は読み取り時に変更ノードを作らない。型付きの入口で受け取った値だけを辞書に保存し、元値に戻したら空の親まで取り除く。生成した既定のスカラー項目は EqualityComparer<T>.Default で元値と比較する。同値なら元値を保持する。精度を区別する例は [Examples.cs](Examples.cs) で Schema と手動の Field に同じ比較規則を渡す。WithComparer で派生した Schema からの自動編集は未対応。

[Domain](Domain/OrderDraft.cs) は通常の Core を参照し、生成型を公開せずにアプリ用の操作を提供する。[Consumer](Consumer/Program.cs) は別 DLL から移動後の古い抽出結果、同じキーの再追加、同値と実変更の同時入力を確認する。実行はリポジトリ直下で `dotnet run --project spikes/Editing/Consumer -c Release`。

[Rows.cs](Rows.cs) では元の位置を既存行の ID、セッションで一意な負数を新規行の ID に使う。並び順の配列は構造変更時だけ作る。キー検索は初回線形で、削除した既存キーは元に戻せるように予約する。行取消は元の位置（範囲外なら末尾）に戻す。行削除でその行の未確定値は破棄する。ランダムな操作 300 回を固定シードで参照リストと照合する。

[生成器](../../src/StructuralView.Generator/StructureSchemaGenerator.Editing.cs) は明示指定した sealed class と record class を対象とする。候補が曖昧な場合は SVGEN002。元の Schema に限り編集を開始できる。元の値を渡す Factory では状態維持の責任を実装者が持つ。コンストラクタの引数との対応は名前と型で判断するため、任意の不変条件や意味上の往復性は自動証明しない。TryBuild は検証済み候補を返すだけで、保存や基準の更新を行わない。

## P4 · Editing, Blazor and the WASM consumer

[Library](Library/Editing.csproj) builds Immutive.StructuralView.Editing without a UI dependency.
[Blazor](Blazor/Blazor.csproj) consumes its bindings and builds a Razor class library.
[Web](Web/App.razor) and [Measure](Measure/Program.cs) compile the same order and translations as the existing Playground.
Only the spike projects define STRUCTURAL_EDITING. The generated Describe method is opt-in via Form = true.
No package or page is deployed by the spike workflow.

```sh
dotnet publish spikes/Editing/Web -c Release -o artifacts/editor
python -m http.server 8181 --bind 127.0.0.1 --directory artifacts/editor/wwwroot
```

Open [the local editor](http://127.0.0.1:8181/) or run in a separate terminal:

```sh
python -m pip install -r site/browser-requirements.txt
python -m playwright install chromium
python spikes/Editing/browser-grid.py
python spikes/Editing/browser.py
```

生成された編集パスを [Form.cs](Library/Form.cs) の UI 非依存の型で接続し、[AutoEditor](Blazor/AutoEditor.razor) がルート直下をタブ、グループをフィールドセット、キー付きリストを表にする。入力の保持には表とセッション内の行 ID を使う。注文固有の処理は初期値、翻訳の補足、入力範囲、新規行の作成、差分の書式、保存の応答。保存先はメモリ内で、失敗時にセッションを置き換えない。

## P5 · Reproduce the measurements

```sh
DOTNET_TieredCompilation=0 dotnet run --project spikes/Editing/Measure -c Release
find spikes/Editing/Measure/obj -name '*.g.cs' -path '*/generated/*' -print0 | xargs -0 wc -c
```

1 万行中 0・1・100 行の数量を 1 → 2 にする。手書き版は [Replace](../../site/Playground/App.razor.cs) と同じ逐次配列置換、生成版は同じ表ハンドルで ByKey を呼び、最後に一度だけ再構築する。毎回出力の一致と、数量と小計の差分件数を確認する。ウォームアップ 3 回後、実行順を交互にした 11 回の各段階の中央値。割当量は当該スレッドの累積割当バイト差で、常駐メモリではない。生成版の開始にはセッション生成、手書き版には既存参照の取得を含む。比較は全変更の列挙まで。DOM、入力変換、UI の再描画、保存は含めない。

### Measurement snapshot

[3bfde62 / Linux runner](https://github.com/Immutive/StructuralView/actions/runs/50305865128/job/155171330450) の計測ジョブ。各セルは **µs / B**。手書き版の再構築は入力に含む。比較は新旧の注文同士で同一の Schema を使用する。

| 行数 | 方式 | 開始 | 入力 | 再構築 | 比較 |
|---:|---|---:|---:|---:|---:|
| 0 | 手書き | 0.00 / 0 | 0.00 / 0 | — | 1.30 / 384 |
| 0 | 生成 | 0.10 / 96 | 0.10 / 152 | 0.10 / 0 | 0.40 / 384 |
| 1 | 手書き | 0.10 / 0 | 75.80 / 80,232 | — | 6,748.80 / 935,928 |
| 1 | 生成 | 0.30 / 96 | 146.30 / 1,152 | 756.00 / 242,272 | 6,646.20 / 935,928 |
| 100 | 手書き | 0.10 / 0 | 7,106.00 / 8,023,200 | — | 6,901.00 / 1,406,592 |
| 100 | 生成 | 0.50 / 96 | 573.00 / 261,632 | 774.10 / 262,072 | 6,920.30 / 1,406,592 |

1 行では手書き版が時間・割当量ともに有利。100 行では、同じ表ハンドルを使い回して候補を最後に一度だけ作る場合に生成版が有利。256 行以上では 2 回目のキー検索時に元の一覧の索引を作る。しきい値は暫定値。キーの重複検証用集合は行数に合わせて確保する。手書きで一括更新する実装との優劣や、ブラウザーで 1 万行を描画する速度は判定できない。

同じ注文の生成ファイルは読み取り 13,648 B、フォームを含む編集 3,241 B（UTF-8、BOM 込み）。フォーム生成なしの[別計測](https://github.com/Immutive/StructuralView/actions/runs/50305232938/job/155169192349)で編集は 2,666 B。DLL やダウンロード容量とは異なる。

### Adoption boundary

注文固有の非空・非コメント行を比較。既存画面の注文入力部分は App.razor 57–83 行、App.razor.cs 88–117 行、Workshop.cs 51–59 行で計 60 行。試作の Web/App.razor 全体は 52 行で、ほかに編集の属性指定とプロジェクト参照が必要。既存画面には選択や複数の出力形式があり、試作には保存再試行や個別取消がある。比較範囲が異なるので一律の削減率とはみなさない。共通コンポーネントと生成器の開発費もある。

P5 時点の判断案は **編集基盤の試作を継続し、汎用 UI の公開は保留**。制約は、単一階層のグループと表、注文内で一意な項目名、int・decimal・string、アプリ側の新規行 Factory。当時の画面では入力ごとに候補と表示項目を再構築するため、一括計測の効果をそのまま期待できない。大きな表の仮想化、入力確定時の再構築、コンストラクタ検証失敗の UI 表示、同名項目を持つ別モデル、公開 API の絞り込みが次の検証対象。

### Regression checks

- The [first browser run](https://github.com/Immutive/StructuralView/actions/runs/50305865128/job/155171329931) showed “Delivery” in the Japanese UI. The host now starts with the Japanese satellite culture. The test checks both translated field names and language changes while editing.
- [browser.py](browser.py) also checks that the exact fee survives a failed save followed by a successful retry. The CI artifact contains the static wwwroot and screenshots, with a seven-day retention period.
- [Examples.cs](Examples.cs) checks that a second lookup in a large table detects an ambiguous key and that newly inserted rows remain accessible after indexing.

## Store editor · additional WASM checks

Use the same publish command and browser runner as P4. Open [50 products](http://127.0.0.1:8181/?store=50)
or [10,000 products](http://127.0.0.1:8181/?store=10000). The data is synthetic and kept in memory.
[StoreLab.cs](Web/StoreLab.cs) contains the model, translations, validation mapping and in-memory save.

### 保存前に何を保証するか

- 二つの配送方法が同じ DeliveryWindow インスタンスから始まる。通常便側の最短日数を 10 から 30 にすると最長日数 20 を越える。DeliveryWindow のコンストラクタが拒否したときに、通常便側の 2 項目だけにエラーを付ける。速達便側は 10 ～ 20 のまま。最長日数を 40 に直すと確認・保存できる。
- グループ内の項目はルートからの経路、表内は表と行トークンと項目で入力を識別する。25 行目で不完全な数値を入力し、26 行目へ移動させる。非表示のページにもエラーがあることをタブで示す。変更確認からエラー行を含むページへ戻り、移動先で訂正し、保存後の並びと値を検査する。
- 行は 25 行ごとにページを切り替える。スクロール仮想化は使っていない。表示中の行だけを評価し、更新した行の上限値を再計算する。全体の比較と保存には改めてモデルを再構築する。変更された行の構築に失敗し得るモデルには、別途エラーの対応付けが必要。
- この試作で扱う表はルート直下、列はスカラー。グループは再帰的に表示する。エラーの対応付けと翻訳の補足はアプリ側で記述する。任意の項目 ID に含まれる区切り文字のエスケープや、エラー項目自体への自動フォーカスは未対応。

### Browser timing protocol

The browser test checks 25 rendered rows at both sizes. It edits the final row after a structural change and waits for both the input revision and the computed upper limit to appear in the DOM. A MutationObserver timestamps this update. The next requestAnimationFrame callback is recorded separately. Drop five warm-ups, then report the median and nearest-rank p95 over 30 synthetic input events per size. These intervals exclude loading, review, save and physical display latency. The Headless Chromium runner does not measure actual screen presentation. Compare the two sizes within the same job. Do not attribute all differences to row count.

Review and save timings start at the synthetic click in the page and stop at the matching DOM mutation. The mixed case includes a delivery edit, a row move and two modified products. It runs once. Then change one row per cycle, discard two warm-ups and report the median and maximum of eleven review/save pairs. The save operation rebuilds the immutable model and replaces the session in memory. It includes no disk, device or network I/O.

To distinguish startup cost from payload shape, reopen the same review seven times for each of three pending drafts (mixed, single product price, adjacent move). Report the last five timings and output sizes. The store app records the model build, forced change enumeration, display projection, pair enumeration and HTML formatting separately. Each phase includes any deferred work it triggers. Synthetic inputs only. No input data is logged by the timing probe.

### Review size regression

The expanded output emitted 10,002 HTML rows for an adjacent swap in 10,000 products. The store app now consumes the same display pairs, encodes text and lists changes in relative positions among surviving integer IDs. Added and removed products keep their scalar details. This renderer is specific to this example. It does not change StructuralView's built-in renderer or comparison contract. Moving the first item to the end can still affect every relative position.

### Layout experiment

In the store example, select **比較レイアウト / Compare layout**. The host supplies
[EditorLayout](Blazor/EditorLayout.cs) in [App.razor](Web/App.razor). The empty path
orders tabs. A table path orders columns. Unlisted fields remain in their original
relative order after the listed fields. A group can also select a panel for each
descendant by its full schema path. This lets the two services share minimum,
maximum and fee panels without changing the underlying model. Labels follow the
language switch. The grid uses two columns above 600 CSS pixels and one below.
The original path or row token still identifies the input and its validation state.
The trial assumes unique slash-free IDs and top-level tables.

### Display benchmark

Run `dotnet run -c Release --project spikes/Editing/Measure -- --display`.
Use `--full` to run ForDisplay on the same binary. The WASM equivalent is
`?store=10000#full`. CI compares both paths in both execution orders.
[ReviewCore](ReviewCore/ReviewCore.csproj) compiles the core sources with a spike-only
ForReview entry point. It is not packable. The standard project does not export
this method. ForReview requires differences-only, no default placement and no
placement rules. Other styles go through ForDisplay. A reorder keeps both full
survivor orders on the change and omits unchanged survivors from the display tree.
This does not make key comparison, order storage or review formatting sublinear.
Use ForDisplay when the user needs to browse all survivors.
For 50 and 10,000 order lines it checks counts and hashes of changes, scalar paths and text
in both orders, plus counterpart identity. BENCH columns are row count, scenario,
stage, median microseconds and median bytes allocated on the current thread (three
warm-ups and eleven samples). The .NET and browser scenarios use different models.
Timings are observations, not pass/fail limits.

CI uses control, candidate, candidate, control order for both .NET and Chromium.
Each browser launch has its own state. The uploaded screenshots use the candidate.

### Linked table views

Open `?store=50` or `?store=10000`, then **Products → Linked views**.
[StoreEditor](Web/StoreEditor.razor) owns its query. [TableView](Library/TableView.cs)
filters the valid draft values, sorts and groups the matches and exposes a typed
read-only snapshot for other views. [ProductSummary](Web/ProductSummary.razor) receives the filtered products across all
pages and raises an event by product ID. It has no dependency on table components. Change the price
in the table or use **Price +1** in the summary. Both update the same draft.
Source indices belong to one render. Use product IDs for external references.
A view sort never changes the persisted order. Close the linked view to move or add
rows. The experiment scans all products while linked and binds only the page.
It does not provide background synchronization between independent edit sessions.

**Copy editable columns** copies the current result across pages in display order.
Paste a TSV rectangle into its first editable cell with Ctrl+V. Read-only IDs and
computed totals are skipped. Quotes, doubled quotes and LF or CRLF are supported.
The host validates the rectangle against the current rows and cell types before
writing. A malformed rectangle, overflow or invalid value rejects the entire block.
No rows are created. Single-line plain text uses native input editing. Save still
checks domain rules. Text with a formula prefix is exported with a leading apostrophe.
Use a secure browser context with clipboard permission. The test uses Chromium's
clipboard, not the Excel desktop application or XLSX files.

## 複数の表示と外観の差し替え（#171）

`?store=50` で商品一覧から「集計と絞り込み」を開く。商品詳細は抽出結果の先頭の単価を表と同じ入力処理に結び付ける。「単価の装飾」はアプリが FieldTemplate で生成済みの入力欄を包む例。入力途中の文字列とエラーは同じ行・項目で共有し、集計には最後の有効値を使う。

`?store=restricted` は列ごとに表示・編集・表のコピーを制限する例。商品名をモデルに入れず、単価を編集可能、手数料をコピー可能にする。アプリの信頼境界で値の提供と保存の可否を判定する必要がある。ブラウザー内の制御だけで閲覧済みの値の持ち出しを防ぐことはできない。

注文例では保存失敗と競合の応答を模擬する。成功まで元値と入力を保持する。実際のストレージでの競合検出・解消はアプリの責務。再現手順は [browser-grid.py](browser-grid.py) と [browser.py](browser.py) を参照。

### 入力欄の差し替えと連動コスト

商品一覧で「単価の増減ボタン」を選ぶ。[StoreEditor](Web/StoreEditor.razor) は翻訳や行番号に依存しない Products/Price を対象に [PriceInput](Web/PriceInput.razor) を指定する。InputTemplate が null を返す項目には標準入力を使う。FieldTemplate はどちらも装飾できる。読取専用の項目に入力処理は渡さない。

入力部品には編集中の文字列、ラベル、エラーの有無、貼り付け用の行別パスを渡す。Submit で未完成の文字列も通知し、増減ボタンの有効判定には CanSubmit を使う。検証、元値、取消、差分、保存は共通。コールバックは描画ごとに更新するため、古いものを保持して後から送信しない。非同期候補入力は今回の対象外。

[ブラウザー検査](browser-grid.py) は [計測処理](linked_perf.py) で 50 件と 1 万件を比較する。通常表、詳細・全行集計、連動中の入力欄差し替え、連動中の絞り込み・ソート・グループ化を順方向と逆方向で実行する。先頭の単価を変更し、小計、連動時の詳細・件数・合計が正しくなるまでを DOM 更新時間とする。次の animation frame までの時間は画面への描画完了を保証しない。各回は先頭 5 件を除く 30 操作で計測する。[別 DLL の検査](Consumer/Program.cs) は注文モデルで表の取得、抽出、合計の割当量を測る。ブラウザーのメモリ使用量は含まない。

### 変更強調の差し替え

標準の背景色と輪郭線に加え、商品一覧で「単価の装飾」を有効にするとアプリが変更済みの項目名に ✎ を付ける。FieldView の Changed、Label、OriginalHint を参照し、比較規則は共通のままにする。変更前の値はマウスを合わせたときと個別取消ボタンで確認できる。入力エラーと変更の表示は独立している。

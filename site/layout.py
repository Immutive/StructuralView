"""Shared chrome, landing page and guide layout for the two language trees."""
from html import escape
from itertools import groupby

from content import PAGES, REPOSITORY, _highlight
from decisions import first_look, shared_view, start_links
from first_schema import first_schema
from icons import icon
from navigation import QUICK_START, RELEASE, guides


class Page:
    def __init__(self, ja, route, revision, version):
        self.ja = ja
        self.lang = "ja" if ja else "en"
        self.route = route
        self.path = ("ja/" if ja else "") + route
        self.root = "../" * self.path.count("/") or "./"
        if route == "playground/":
            self.root = "./"  # Blazor uses a base href pointing to the site root.
        self.local = self.root + ("ja/" if ja else "")
        self.version = escape(version)
        self.revision = revision
        self.source = f"{REPOSITORY}/blob/{revision}/"

    def t(self, en, ja):
        return ja if self.ja else en

    def head(self, title, description):
        guide = (f'<link rel="stylesheet" href="{self.root}assets/guide.css?v={self.revision}">'
                 if not self.route or self.route.startswith("docs/") else "")
        tour = ""
        if self.route == "docs/concepts/":
            tour = (f'<link rel="stylesheet" href="{self.root}assets/tour.css?v={self.revision}">'
                    f'<script src="{self.root}assets/tour.js?v={self.revision}" defer></script>')
        return f"""<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{escape(title)} · StructuralView</title>
<meta name="description" content="{escape(description)}">
<meta name="theme-color" content="#ffffff">
<link rel="canonical" href="{PAGES}{self.path}">
<link rel="alternate" hreflang="en" href="{PAGES}{self.route}">
<link rel="alternate" hreflang="ja" href="{PAGES}ja/{self.route}">
<link rel="icon" type="image/svg+xml" href="{self.root}assets/mark.svg">
<link rel="preload" href="{self.root}assets/inter.woff2" as="font" type="font/woff2" crossorigin>
<link rel="stylesheet" href="{self.root}assets/site.css?v={self.revision}">
{guide}
<script src="{self.root}assets/site.js?v={self.revision}" defer></script>{tour}"""

    def nav(self):
        tr = self.t
        other = self.root + ("" if self.ja else "ja/") + self.route
        items = [("", tr("Home", "ホーム")), ("docs/", tr("Guides", "ガイド")),
                 ("playground/", "Playground"), ("docs/public-types/", "API")]
        learn = [("docs/quick-start/", tr(*QUICK_START[1:])),
                 ("docs/concepts/", tr("Explore different views", "図で見方を変える")),
                 ("docs/package-usage/", tr("Track elements by ID", "要素を ID で追う")),
                 ("docs/schema-sources/", tr("Attributes, reflection or code", "スキーマの作り方を選ぶ")),
                 ("#uses", tr("Use cases", "用途から探す")),
                 ("docs/adoption/", tr("Adoption", "導入を検討する"))]
        links = ""
        for route, label in items:
            active = ' aria-current="page"' if route == self.route else (
                ' aria-current="location"' if route == "docs/" and self.route.startswith(route)
                and self.route != "docs/public-types/" else "")
            links += f'<a href="{self.local}{route}"{active}>{label}</a>'
        links += f'<details class="learn"><summary>{tr("Explore", "初めての方へ")}</summary><div>'
        links += "".join(f'<a href="{self.local}{route}">{label}</a>' for route, label in learn)
        links += "</div></details>"
        search = tr("Search docs", "ガイドを検索")
        return f"""<a class="skip" href="{self.local}{self.route}#main">{tr("Skip to content", "本文へ移動")}</a>
<header class="top"><div class="wrap bar">
<a class="brand" href="{self.local}"><img width="32" height="32" src="{self.root}assets/mark.svg" alt="">StructuralView</a>
<nav id="primary" aria-label="{tr('Main', 'メイン')}">{links}</nav>
<button class="search" type="button" aria-label="{search}" aria-haspopup="dialog">{icon('search')}<span>{search}</span><kbd>Ctrl K</kbd></button>
<a class="lang" href="{other}" lang="{tr('ja', 'en')}">{icon('globe')}{tr('日本語', 'English')}</a>
<a class="github" href="{REPOSITORY}" aria-label="GitHub">{icon('github')}</a>
<button class="menu" aria-label="{tr('Menu', 'メニュー')}" aria-expanded="false" aria-controls="primary">{icon('menu')}</button>
</div></header>
<dialog id="search" aria-label="{search}" data-base="{self.local}" data-revision="{self.revision}">
<form method="dialog">{icon('search')}<input type="search" autofocus aria-label="{search}" placeholder="{tr('Search guides, APIs and examples', 'ガイド、API、利用例を検索')}">
<button aria-label="{tr('Close', '閉じる')}">{icon('close')}</button></form>
<div class="matches"></div><div class="sr-only" role="status"></div>
</dialog>"""

    def footer(self):
        tr = self.t
        return f"""<footer><div class="wrap">
<span>© 2026 Immutive</span><a href="{self.source}LICENSE">MIT</a>
<a href="{self.local}docs/compatibility/">{tr("Upgrade guide", "更新ガイド")}</a>
<a href="{REPOSITORY}/releases/tag/v{RELEASE}">{tr("Release", "配布版")} v{RELEASE}</a>
<a href="{REPOSITORY}">GitHub {icon("out")}</a></div></footer>"""

    def shell(self, title, description, body):
        return f"""<!doctype html>
<html lang="{self.lang}">
<head><meta charset="utf-8">
{self.head(title, description)}</head>
<body>{self.nav()}
{body}
{self.footer()}</body></html>"""

    def version_label(self):
        if self.route == "docs/editing/":
            return self.t("Development · main", "開発版 · main")
        if self.route in ("docs/quick-start/", "docs/first-schema/", "docs/schema-sources/") or self.version == RELEASE:
            return f'{self.t("Release", "配布版")} v{RELEASE}'
        return f'{self.t("Development", "開発版")} {self.version}'

    def edition(self):
        tr = self.t
        if self.route == "docs/quick-start/":
            return f"""<div class="edition"><b>{self.version_label()}</b>
<a href="{self.root}assets/FirstView.zip" download>{tr("Download ZIP", "サンプル ZIP")}{icon("arrow")}</a></div>"""
        target = "docs/quick-start/"
        action = tr("Quick start", "属性で試す") if self.version == RELEASE else tr("Release quick start", "配布版で試す")
        return f"""<div class="edition">
<b>{self.version_label()}</b>
<a href="{self.local}{target}">{action}{icon('arrow')}</a></div>"""

    def app(self, shell, outputs):
        tr = self.t
        example = f"""<noscript><p>{tr("Enable JavaScript to run the requested input. The fixed recording below uses example 48.", "指定した入力で実行するには JavaScript を有効にしてください。下には固定の例 48 を示します。")}</p></noscript>
<div class="recording">
<h2>{tr("Recorded example 48 · a moved line", "例 48 の実行記録 · 明細を並べ替える")}</h2>
<p>{tr("The new price of line 7 is 50. Matching by ID follows it. Reading the first line finds line 8 at 20.", "明細 7 の新しい単価は 50 円です。ID で追うと 50 円、先頭を読むと明細 8 の 20 円になります。")}</p>
<pre><code>{escape(outputs['48'][49])}</code></pre>
<div class="actions">
<a class="btn primary" href="{self.local}docs/keys/">{tr("Try the diagram", "図で試す")}</a>
<a class="btn" href="{self.source}site/Scenarios/Case48.cs">{tr("C# source", "C# のコード")}{icon('out')}</a>
</div>
</div>
<div class="actions">
<a href="{self.local}docs/use-cases/">{tr("All examples", "すべての利用例")}</a>
<a href="{self.local}docs/workflows/">{tr("Recorded workflows", "実務例の実行記録")}</a>
</div>"""
        recovery = f"""<span
 data-wasm="{tr("This browser needs WebAssembly to run C#. Enable it or try another browser.", "C# の実行には WebAssembly が必要です。有効にするか、対応するブラウザーで開いてください。")}"
 data-script="{tr("The startup script did not load. Check your connection and script permissions.", "起動用スクリプトを読み込めませんでした。通信状況とスクリプトの許可設定を確認してください。")}"
 data-startup="{tr("The .NET runtime could not start. Check network access to WebAssembly files.", ".NET を起動できませんでした。WebAssembly ファイルの通信が許可されているか確認してください。")}"
 data-runtime="{tr("The Playground stopped. Reload to start a new session.", "実行が停止しました。再読み込みすると最初から試せます。")}"></span>
<button type="button">{tr("Reload", "再読み込み")}</button>"""
        for marker, value in {
            'lang="en"': f'lang="{self.lang}"', 'href="./"': 'href="' + tr("../", "../../") + '"',
            "<!-- site-head -->": self.head("Playground", tr(
                "Compare two orders with StructuralView in your browser.", "ブラウザーで 2 つの注文の差分を確認できます。")),
            "<!-- site-nav -->": self.nav(), "<!-- site-footer -->": self.footer(),
            "<!-- edition -->": f'<div class="edition"><b>{tr("Compare", "比較")} v{RELEASE} · {tr("Drafts and validation on main", "編集と入力検証は開発版")}</b><a href="{self.local}docs/quick-start/">{tr("Release quick start", "配布版で試す")}{icon("arrow")}</a></div>',
            "<!-- static-example -->": example,
            "<!-- loading -->": tr("Loading the .NET Playground…", ".NET Playground を読み込んでいます…"),
            "<!-- recovery -->": recovery,
        }.items():
            if shell.count(marker) != 1:
                raise ValueError(f"Unexpected Blazor template marker {marker}")
            shell = shell.replace(marker, value)
        return shell

    def home(self, sample, outputs, intro_guide, reports):
        tr = self.t
        promise = tr("One schema for immutable C# data.", "不変の C# モデルに、ひとつの定義を。")
        intro = tr("StructuralView generates a type-safe schema for diffs and multilingual reports with .NET .resx labels.",
                   "属性から型安全なスキーマを自動生成。差分検出と多言語レポートに使い、項目名は .NET の .resx で翻訳できます。")
        example = sample[self.lang]
        code = "".join(
            f'<pre id="{kind}"{hidden}><code>{_highlight(sample[kind], "csharp", "")}</code></pre>'
            for kind, hidden in (("typed", ""), ("plain", " hidden")))
        def button(key, name, symbol="", active=False):
            return (f'<button aria-controls="{key}" aria-pressed="{str(active).lower()}">'
                    f'{icon(symbol) if symbol else ""}{name}</button>')
        table = example["table"]
        for label, kind in ((tr("Modified", "変更"), "Modified"), (tr("Unchanged", "変更なし"), "Unchanged")):
            table = table.replace(f"<td>{label}</td>", f'<td data-kind="{kind}"><span class="chip">{label}</span></td>')
        uses = [
            ("49", 50, "display", "layers", tr("Log changes hidden on screen", "画面で隠した変更も記録する"),
             tr("Show only the price. Check whether shipping still counts as a change.",
                "画面に単価だけを表示して、送料の変更を数えるかどうかを選びます。")),
            ("15", 2, "extensions", "branch", tr("Add a calculated field", "計算項目を追加する"),
             tr("Calculate an amount for just one line without changing the stored model.",
                "保存する型はそのままで、選んだ明細の金額だけを計算します。")),
            ("24", 7, "selection-parts", "book", tr("Reopen a saved report", "前回選んだ項目を復元する"),
             tr("Restore a choice of fields and identify which settings need attention after an upgrade.",
                "保存した指定を復元し、更新後に見直す必要がある項目を特定します。")),
        ]
        cards = "".join(f"""<div>{icon(symbol)}<h3>{title}</h3><p>{text}</p>
<a href="{self.local}playground/?case={case}&amp;value={value}">{tr("Try it", "試す")} <span class="sr-only">{title}</span>{icon("arrow")}</a>
<a href="{self.local}docs/{route}/">{tr("Guide", "解説")}<span class="sr-only"> {title}</span></a></div>"""
                        for case, value, route, symbol, title, text in uses)
        body = f"""<main id="main">
<section class="wrap hero">
<div class="promise">
<h1 lang="en">Define once. <span>View anywhere.</span></h1>
<p><strong>{promise}</strong>{intro}
{tr("Development preview", "開発版")} · <a href="{self.local}docs/editing/#{tr("validate-an-existing-model", "構築済みのモデルを検証する")}">{tr("Validate a model", "モデルを検証する")}</a> ·
<a href="{self.local}playground/?edit=draft">{tr("Edit a draft", "下書きを編集する")}{icon("arrow")}</a></p>
<div class="actions">
<a class="btn primary" href="{self.local}docs/quick-start/">{icon("code")}{tr("Run this example", "この例を動かす")}</a>
<a class="btn" href="{self.local}playground/">{icon("play")}{tr("Compare in Playground", "注文を比較する")}</a>
</div>
<a class="compare-sources" href="{self.local}docs/schema-sources/">{tr("Try the same report with attributes, reflection or code", "同じ例で属性・リフレクション・コードを比べる")} {icon('arrow')}</a>
<small><a href="{REPOSITORY}">{icon('github')} GitHub</a> · <a href="{self.source}LICENSE">MIT</a> · .NET 10 / 11 · {tr("C# 14 generator", "C# 14 ソース生成")}</small>
</div>
{reports}
</section>
<section class="problem"><div class="wrap">
<div class="pitch">
<h2>{tr("Same data, different values?", "画面と帳票で値が違う？")}</h2>
<p>{tr("After you reorder the lines, the screen shows a unit price of 50 for line 7. The report says 20. Which line is it reading?",
       "並べ替えたあと、明細 7 の単価は画面で 50 円、帳票で 20 円。どこで食い違ったのでしょうか。")}</p>
<div class="actions">
<a class="btn primary" href="{self.local}playground/?case=48&amp;value=50">{icon("play")}{tr("Compare key and position", "キーと位置で比べる")}</a>
<a class="btn" href="#uses">{tr("Find my use case", "用途から探す")}{icon("arrow")}</a>
</div><small>{tr("Runs in your browser. No SDK needed.", "ブラウザーで実行できます。SDK は不要です。")}</small></div>
{first_look(outputs, tr)}
</div></section>
<section class="wrap showcase" id="example">
<div class="reuse"><div>
<h2>{tr("When the rule changes, what needs editing?", "照合ルールを変えたら、どこを直す？")}</h2>
<p class="reason">{tr("The screen followed ID 7. The report picked the first line, now ID 8. If each view picks its own line, check the screen, report and audit log for the same mistake.",
                      "画面は ID 7 を追い、帳票は先頭に移った明細 8 を読んでいました。明細の選び方を個別に実装していると、画面・帳票・監査ログのそれぞれで修正箇所を探すことになります。")}</p>
<p class="reason">{tr("A lookup takes one line of C#. You can share it in a helper. With StructuralView, define the key once in the schema. Switch from unit price to subtotal below. All three outputs follow the same ID, and the stored model stays the same.",
                      "ID で探すだけなら C# の 1 行で済み、共通関数にもできます。StructuralView では、照合に使う ID をスキーマに一度だけ定義します。図で単価から小計に切り替えてみてください。保存する型はそのままで、三つの出力が同じ明細を追います。")}
<a href="{self.local}docs/keys/#{tr('declare-a-matching-key-with-an-attribute', '照合キーを属性で宣言する')}">{tr("Declare the key in C#", "照合キーを属性で宣言する")} {icon("arrow")}</a></p>
</div>{shared_view(sample['tour'][self.lang], tr)}</div>
<div class="section-title"><h3>{tr("Compare several fields", "複数の項目を比較する")}</h3>
<a href="{self.local}playground/">{tr("Compare these orders", "注文の変更点を比べる")} {icon('arrow')}</a></div>
<div class="demo">
<div class="editor">
<div class="tabbar" data-tabs>{button("typed","StructuralView",active=True)}{button("plain",tr("Standard C#", "標準 C#"))}</div>
{code}
</div>
<div class="preview">
<div class="tabbar" data-tabs>{button("table",tr("Table","表"),"table",True)}{button("tree",tr("Tree","ツリー"),"tree")}{button("markdown","Markdown","markdown")}</div>
<div id="table">{table}
<p class="note">{icon("check")} {tr("2 changes", "2 件の変更")}<span>{tr("Line 7 still totals 100. The quantity doubled.", "明細 7 は数量が倍になり、小計は 100 のままです。")}</span></p></div>
<div id="tree" hidden>{example["tree"]}</div>
<pre id="markdown" hidden><code>{escape(example["markdown"])}</code></pre></div>
</div>
<p class="caption">{tr("Both examples compare the same three values. Each order contains exactly one line with ID 7.",
                      "どちらの例も同じ 3 項目を比較します。変更前後に明細 ID 7 が 1 件ずつある例です。")}
<a href="{self.source}site/OrderSample/Program.cs">{tr("Full example", "実行例の全体")} {icon('out')}</a></p>
</section>
<section class="wrap further" id="uses"><div class="section-title">
<h2>{tr("What are you building?", "どんな場面で使いたいですか？")}</h2>
<a href="{self.local}docs/use-cases/">{tr("Browse all examples", "すべての利用例")} {icon('arrow')}</a></div>
<div class="paths">{cards}</div>
<details class="customize"><summary>{tr("Customize fields and calculations in C#", "C# で項目の選択、動的な定義、計算の追加を試す")}</summary>
{first_schema(intro_guide, self.local, tr)}
</details></section>
<section class="wrap fit">
<h2>{tr("Which tool fits your task?", "自分の用途に合うのは？")}</h2>
<p>{tr("For a single lookup, start with C# or LINQ. For object conversion, consider a mapper. For a list of changes, look at a diff library.",
       "値を一つ探すなら C# や LINQ、型を変換するならマッパー、差分を列挙するなら比較専用のライブラリが候補です。")}</p>
<p>{tr("Consider StructuralView when sales, approvals and audits need to share field selections, calculations and matching rules.",
       "販売管理の画面、承認用の帳票、監査ログで、項目の選択・計算・照合ルールを共有したいときに StructuralView が役立ちます。")}
<a href="{self.local}docs/competitors/">{tr("Comparison scope and measurements", "比較条件と計測結果")} {icon("arrow")}</a></p></section>
<section class="start"><div class="wrap"><div>
<h2>{tr("Try one report first", "まずは帳票を一つだけ")}</h2>
<p>{tr("Start with two immutable, acyclic snapshots. Compare the result with your current report before switching.",
       "不変かつ非循環のデータを変更前後で用意し、今の帳票と見比べてから切り替えられます。")}</p></div>
<div class="actions">
<a class="btn" href="{self.local}docs/adoption/">{tr("Is it a fit?", "導入を検討する")}</a>
<a class="btn primary" href="{self.local}docs/quick-start/">{tr("Quick start", "属性で試す")} · v{RELEASE} {icon("arrow")}</a>
</div></div></section>
</main>"""
        return self.shell(tr("Compare .NET data and produce multilingual reports", ".NET の差分検出と多言語レポート"), promise + " " + intro, body)

    def guide(self, source, data):
        tr = self.t
        pages = list(guides(self.ja))
        index = next(i for i, item in enumerate(pages) if item[0] == self.route)
        side = ""
        for section, items in groupby(pages, key=lambda page: page[2]):
            # Keep orientation links visible wherever the reader enters the guide.
            # 検索から途中の節に来た場合も、導入と現在の分野をすぐ開けるようにする。
            expanded = section in (pages[0][2], pages[index][2])
            side += f'<details{" open" if expanded else ""}><summary>{escape(section)}</summary>'
            for route, label, _ in items:
                active = ' aria-current="page"' if route == self.route else ''
                side += f'<a href="{self.local}{route}"{active}>{escape(label)}</a>'
            side += "</details>"
        toc = "".join(f'<a class="level{level}" href="#{escape(slug)}">{escape(text)}</a>'
                      for level, slug, text in data["toc"])
        mobile = ""
        if toc:
            label = tr("On this page", "このページの目次")
            mobile = f'<details class="local-toc"><summary>{label}</summary>{toc}</details>'
            toc = f'<h2>{label}</h2>' + toc
        title, html = data["title"], data["html"]
        if self.route == "docs/":
            prompt = tr("Search for a task, API or example", "操作、API、利用例を検索")
            search = (f'<button type="button" class="find-guide" data-open-search aria-haspopup="dialog">'
                      f'{icon("search")} {prompt}<kbd>Ctrl K</kbd></button>')
            html = search + start_links(html)
            mobile = ""
        article_class = {"docs/": ' class="guide-home"', "docs/quick-start/": ' class="quick-start"',
                         "docs/first-schema/": ' class="quick-start"'}.get(self.route, "")
        version = self.edition() if self.route in ("docs/quick-start/", "docs/package-usage/") else ""
        if not version and self.route != "docs/":
            toc = f'<div>{self.version_label()}</div>' + toc
        body = f"""<main id="main" class="wrap guide">
<button class="guide-toggle" aria-expanded="false" aria-controls="guides">{icon("book")}{tr("Browse guides", "ガイドを選択")}{icon("menu")}</button>
<nav class="side" id="guides" aria-label="{tr('Guides','ガイド')}">{side}</nav>
<article{article_class}>
<div class="crumb"><a href="{self.local}docs/">{tr("Docs","ガイド")}</a> / {escape(pages[index][2])}</div>
{version}<h1>{escape(title)}</h1>
{mobile}{html}
<a class="source" href="{self.source}{source}">{icon('github')}{tr("View source", "原文を見る")} {icon('out')}</a>
</article>
<aside class="toc">{toc}</aside>
</main>"""
        return self.shell(title, data["text"][:154], body)

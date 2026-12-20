"""Exercise the published files under the same subpath used by GitHub Pages."""
import argparse
from collections import Counter
from contextlib import contextmanager
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from io import BytesIO
from itertools import zip_longest
import json
import os
import subprocess
from xml.etree import ElementTree
from pathlib import Path
from threading import Thread
from zipfile import ZipFile

from markdown_it import MarkdownIt
from playwright.sync_api import expect, sync_playwright

from browser_checks import check_published, check_search_targets, check_slider, read_site_file
from catalog import entries, workflow_registry, workflows as workflow_entries
from content import PAGES, REPOSITORY
from navigation import RELEASE
from verify_examples import checkpoints, results, verify_results

ROOT = Path(__file__).resolve().parents[1]
PUBLIC = ROOT / "artifacts/pages"
PREFIX = "/StructuralView/"


class Handler(SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=str(PUBLIC), **kwargs)

    def log_message(self, *args):
        pass

    def do_GET(self):
        if not self.path.startswith(PREFIX):
            return self.send_error(404)
        self.path = "/" + self.path[len(PREFIX):]
        super().do_GET()


@contextmanager
def serve():
    with ThreadingHTTPServer(("127.0.0.1", 0), Handler) as server:
        worker = Thread(target=server.serve_forever, daemon=True)
        worker.start()
        try:
            yield f"http://127.0.0.1:{server.server_port}{PREFIX}"
        finally:
            server.shutdown()
            worker.join()


def fits(page):
    page.evaluate("document.fonts.ready")
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), page.url
    assert page.locator("h1").count() == 1
    assert page.evaluate("""() => [...document.images].every(image => image.complete && image.naturalWidth)"""), page.url


def check_guides(page, base):
    page.goto(base)
    fits(page)
    expect(page.locator("#table [data-kind=Modified]")).to_have_count(2)
    expect(page.locator("#typed")).to_contain_text("ByKey(7)")
    page.locator('[aria-controls="plain"]').click()
    expect(page.locator("#plain")).to_contain_text("Single(")
    page.locator('[aria-controls="tree"]').click()
    expect(page.locator("#tree")).to_contain_text("Shipping fee")
    page.locator('[aria-controls="markdown"]').click()
    expect(page.locator("#markdown")).to_contain_text("| Item |")
    assert not page.evaluate("performance.getEntriesByType('resource').some(e=>e.name.includes('/_framework/'))")
    page.keyboard.press("Control+k")
    expect(page.locator("#search input")).to_be_focused()
    page.keyboard.type("Select fields")
    match = page.locator(".matches a").first
    expect(match).to_contain_text("Select fields")
    page.keyboard.press("ArrowDown")
    expect(match).to_be_focused()
    page.keyboard.press("Enter")
    page.wait_for_url(base + "docs/selection/")
    fits(page)
    page.locator(".toc a").first.click()
    assert "#" in page.url
    page.locator(".lang").click()
    expect(page.locator("h2:target")).to_have_text("スキーマのツリーから項目を選ぶ")
    assert page.url.startswith(base + "ja/docs/selection/#")
    page.goto(base + "docs/display/#exclude-shipping-from-the-comparison-or-hide-it-in-the-display")
    page.locator(".lang").click()
    expect(page.locator("h2:target")).to_have_text("比較から外すか、表示だけで隠すか")
    page.goto(base + "ja/docs/selection/")
    page.set_viewport_size({"width": 375, "height": 812})
    fits(page)
    page.locator(".guide-toggle").click()
    design = page.locator('.side [href$="/docs/design/"]')
    design.locator("..").locator("summary").click()
    design.click()
    expect(page.locator("h1")).to_contain_text("概念設計")
    page.locator(".search").click()
    page.locator("#search input").fill("キーで照合する")
    expect(page.locator(".matches a").first).to_contain_text("キーで照合する")
    page.keyboard.press("Escape")
    expect(page.locator("#search")).not_to_be_visible()
    page.locator(".menu").click()
    page.locator("#primary a").first.click()
    page.wait_for_url(base + "ja/")
    fits(page)
    expect(page.locator("#table")).to_contain_text("送料")


def check_first_schema(page, home, japanese):
    page.locator(".customize summary").click()
    # Compare the rendered fragments and clipboard independently against each executable file.
    # 表示した断片とコピーされた全文を、それぞれ実行検査の対象となる原稿と照合する。
    guide = ROOT / ("docs/first-schema.ja.md" if japanese else "docs/first-schema.md")
    tokens = MarkdownIt().parse(guide.read_text(encoding="utf-8"))
    programs = [t.content for t in tokens if t.type == "fence" and t.info == "csharp"]
    outputs = [t.content.strip() for t in tokens if t.type == "fence" and t.info == "text"]
    page.evaluate("""Object.defineProperty(navigator, 'clipboard', {value: {
        writeText: async text => { window.copiedProgram = text; }
    }})""")
    at = page.locator
    for index, key in enumerate(("attribute", "runtime", "extend")):
        if index:
            at(".schema-modes :checked").press("ArrowRight")
        expect(at("#choose-" + key)).to_be_checked()
        expect(at(".schema-panel:visible")).to_have_count(1)
        panel = at("#code-" + key)
        expect(panel).to_be_visible()
        usage, model = programs[index].removeprefix("using Immutive.StructuralView;\n\n").rstrip().rsplit("\n\n", 1)
        assert panel.locator(".quote-model code").text_content().rstrip() == model
        assert panel.locator(".quote-usage code").text_content().rstrip() == usage
        assert panel.locator("samp").text_content() == outputs[index]
        assert panel.locator(".full-code").evaluate("a => a.href").startswith(home + "docs/first-schema/#")
        assert panel.locator(".setup").evaluate("a => a.href") == home + "docs/first-schema/"
        for width in (1280, 821, 375, 320):
            page.set_viewport_size({"width": width, "height": 860})
            fits(page)
            assert at(".starter,.schema-modes,.schema-panel:visible pre,.schema-panel:visible .schema-links").evaluate_all(
                "els => els.every(e => e.scrollWidth <= e.clientWidth + 1)"), (key, width)
        panel.locator(".copy-program").click()
        expect(panel.locator(".copy-program")).to_have_text("コピーしました" if japanese else "Copied")
        assert page.evaluate("window.copiedProgram") == programs[index]
    page.evaluate("() => { navigator.clipboard.writeText = async () => { throw new Error('Denied'); }; }")
    panel.locator(".copy-program").click()
    expect(panel.locator(".full-code")).to_be_focused()
    at("#choose-extend").press("ArrowRight")
    expect(at("#choose-attribute")).to_be_checked()
    at(".customize summary").click()


def verify_reports(page, japanese):
    at = page.locator
    expect(at("#sample-ja" if japanese else "#sample-en")).to_be_checked()
    for lang, field, status in (("ja", "ノード / web / ポート", "変更"), ("en", "Nodes / web / Port", "Modified")):
        at(f"label[for=sample-{lang}]").click()
        expect(at(".report-code .render:visible")).to_contain_text(f'GetCultureInfo("{lang}")')
        rows = at(".reports tbody:visible tr")
        expect(rows).to_have_count(5)
        expect(rows.last.locator("td")).to_have_text([field, "80", "443", status])
        expect(rows.nth(1).locator("td").nth(2)).to_have_text("60")
        at("#sample-changes").press("ArrowRight")
        expect(at(".reports ul:visible").first).to_contain_text("prod")
        expect(at(".reports ul:visible").first).to_contain_text("5432")
        at("#sample-current").press("ArrowLeft")
    at("#sample-cs").press("ArrowRight")
    expect(at(".typed-fields")).to_be_visible()
    expect(at(".typed-fields dd")).to_have_text(["Scalar", "Group", "Repeated"])
    expect(at(".typed-fields code")).to_contain_text('fields.Nodes.ByKey("web").Port')
    at("#sample-fields").press("ArrowRight")
    expect(at(".report-demo .resources")).to_be_visible()
    expect(at(".resources tbody tr").last.locator("th,td")).to_have_text(["Node_Port", "Port", "ポート"])
    at("#sample-resx").press("ArrowRight")
    at("label[for=sample-ja]" if japanese else "label[for=sample-en]").click()


def check_schema_sources(page, home, japanese, *, scripts=True):
    at = page.locator
    at(".compare-sources").click()
    expect(page).to_have_url(home + "docs/schema-sources/")
    figure = at(".schema-flow")
    assert figure.locator(".full-code").evaluate("a => a.href") == (
        home.removesuffix("ja/") + "assets/SchemaSources.zip")
    expect(figure.locator("#sample-ja" if japanese else "#sample-en")).to_be_checked()
    for width in (1280, 320):
        page.set_viewport_size({"width": width, "height": 860})
        fits(page)
        for scope, count in (("all", 5), ("web", 3)):
            at(f"label[for=sample-{scope}]").click()
            for name, expression in (("attributes", "App.StructureSchema"), ("reflection", "From<App>"),
                                     ("code", "DefineApp()")):
                source = at(f"#sample-{name}")
                expect(source).to_be_checked()
                expect(figure.locator(".flow-line:first-of-type code:visible") if False else
                       figure.locator(".flow-line").first.locator("code:visible")).to_contain_text(expression)
                rows = figure.locator("tbody:visible tr")
                expect(rows).to_have_count(count)
                expect(rows.last.locator("td").nth(1)).to_have_text("80")
                expect(rows.last.locator("td").nth(2)).to_have_text("443")
                assert figure.evaluate("e => e.scrollWidth <= e.clientWidth + 1")
                source.press("ArrowRight")
            at("#sample-changes").press("ArrowRight")
            current = figure.locator("ul:visible").first
            expect(current).to_contain_text("443")
            assert ("5432" in current.inner_text()) == (scope == "all")
            at("#sample-current").press("ArrowLeft")
        for lang, column in (("en", "Port"), ("ja", "ポート")):
            at(f"label[for=sample-{lang}]").click()
            expect(figure.locator("tbody:visible tr").last).to_contain_text(column)
    copy = figure.locator(".copy-program")
    if scripts:
        def download(name):
            url = home.removesuffix("ja/") + "assets/" + name + ".zip"
            return ZipFile(BytesIO(read_site_file(url)))

        with download("SchemaSources") as sample, download("FirstView") as starter:
            code = sample.read("Program.cs").decode()
            for name in ("FirstView.csproj", "Labels.resx", "Labels.ja.resx"):
                assert sample.read(name) == starter.read(name)
        page.evaluate("""Object.defineProperty(navigator, 'clipboard', {value: {
            writeText: async text => { window.copiedProgram = text; }
        }})""")
        copy.click()
        assert page.evaluate("window.copiedProgram") == code
    else:
        expect(copy).to_be_hidden()
        expect(figure.locator(".full-code")).to_be_visible()
    page.goto(home)


def check_first_visit(page, base):
    at = page.locator
    version = ElementTree.parse(ROOT / "Directory.Build.props").findtext("PropertyGroup/Version")
    if "-" not in version:
        assert version == RELEASE, (version, RELEASE)
    for prefix in ("", "ja/"):
        home = base + prefix
        page.goto(home)
        expect(at("h1")).to_have_text("Define once. View anywhere.")
        expect(at("h1")).to_have_attribute("lang", "en")
        concepts = (("不変", "差分検出", "レポート", "多言語", "型安全", "自動生成") if prefix
                    else ("immutable", "diffs", "reports", "multilingual", "type-safe", "generates"))
        for concept in (".NET", "C#", ".resx", *concepts):
            expect(at(".promise p")).to_contain_text(concept)
        quick = home + "docs/quick-start/"
        assert at(".hero .primary").evaluate("a => a.href") == quick
        assert at(".hero .btn:not(.primary)").evaluate("a => a.href") == home + "playground/"
        validation = "構築済みのモデルを検証する" if prefix else "validate-an-existing-model"
        assert at(".promise a[href*='docs/editing/#']").evaluate("a => decodeURI(a.href)") == (
            home + "docs/editing/#" + validation)
        assert at(".promise a[href$='?edit=draft']").evaluate("a => a.href") == home + "playground/?edit=draft"
        expect(at(".report-code .model")).to_contain_text("StructureDisplayResource(typeof(Labels))")
        expect(at(".report-code .compare")).to_contain_text("App.StructureSchema.Compare(before, after)")
        question = "画面と帳票で値が違う？" if prefix else "Same data, different values?"
        expect(at(".hero + .problem h2")).to_have_text(question)
        for width in (1280, 821, 375, 320):
            page.set_viewport_size({"width": width, "height": 860})
            fits(page)
            # The promise should precede the question and diagram even when the grid stacks.
            # 縦並びでも製品の価値を示してから、問いと図に進む。
            title, value, problem, diagram = [
                at(selector).bounding_box() for selector in ("h1", ".promise p", ".problem h2", ".first-look")
            ]
            assert title["y"] + title["height"] <= value["y"], (prefix, width)
            assert value["y"] + value["height"] <= min(problem["y"], diagram["y"]), (prefix, width)
            # When stacked, the model and the code that uses it come before the question.
            expect(at(".report-code .model")).to_be_in_viewport(ratio=1)
            expect(at(".report-code .compare")).to_be_in_viewport(ratio=1)
            starter = at(".report-demo").bounding_box()
            assert starter["y"] + starter["height"] <= min(problem["y"], diagram["y"])
            if width > 820:
                expect(at(".problem h2")).to_be_in_viewport(ratio=1)
            expect(at(".first-look")).to_be_visible()
            assert at(".report-demo,.report-code pre,.report-options,.reports").evaluate_all(
                "els => els.every(e => e.scrollWidth <= e.clientWidth + 1)"), (width, prefix)
            assert at(".bar,.first-look,.tracking,.consumers,.field-choice,.shared-view").evaluate_all(
                "els => els.every(e => e.scrollWidth <= e.clientWidth + 1)")
        verify_reports(page, bool(prefix))
        check_schema_sources(page, home, bool(prefix))
        check_first_schema(page, home, bool(prefix))
        views = at(".consumers:visible strong")
        prices = ["50", "単価 · 50" if prefix else "Unit price · 50", "100 → 50"]
        expect(views).to_have_text(prices)
        at("#choose-price").press("ArrowRight")
        expect(views).to_have_text(["100", "小計 · 100" if prefix else "Subtotal · 100",
                                    "変更なし" if prefix else "No change"])
        at("#choose-subtotal").press("ArrowLeft")
        expect(views).to_have_text(prices)
        result = at(".first-look .decision-result:visible")
        expect(result).to_contain_text("ID 7 → 8")
        expect(result).to_contain_text("100 → 20")
        at(".how summary").press("Enter")
        expect(at(".how code:visible")).to_have_text("ByIndex(0)")
        expect(at(".mini-tree em")).to_be_hidden()
        at("#follow-8").press("ArrowRight")
        expect(at("#follow-7")).to_be_checked()
        expect(at(".how code:visible")).to_have_text("ByKey(7)")
        expect(at(".mini-tree em")).to_be_visible()
        expect(result).to_contain_text("ID 7 → 7")
        expect(result).to_contain_text("100 → 50")
        expect(result.locator(".tracking .tracked")).to_have_count(2)
        assert at(".pitch .primary").evaluate("a => a.href") == home + "playground/?case=48&value=50"
        at(".pitch a[href='#uses']").click()
        expect(at("#uses h2")).to_be_in_viewport()
        assert at(".paths a[href*='?case=']").evaluate_all("els => els.map(e => e.search)") == [
            "?case=49&value=50", "?case=15&value=2", "?case=24&value=7"]
        at(".menu").click()
        at(".learn summary").press("Enter")
        page.keyboard.press("Escape")
        expect(at(".learn summary")).to_be_focused()
        at(".learn summary").press("Space")
        at(".learn a[href$='/concepts/']").click()
        page.wait_for_url(home + "docs/concepts/")
        expect(at("#tour")).to_be_visible()
        expect(at("#tour + .table-scroll")).to_be_hidden()
        expect(at("#extra-line")).to_be_hidden()
        price = "単価" if prefix else "Unit price"
        subtotal = "小計" if prefix else "Subtotal"
        shipping = "送料" if prefix else "Shipping"
        output = at("#tour-report")
        expect(output).to_contain_text(price)
        expect(output).not_to_contain_text(shipping)
        initial = output.inner_html()
        definition = at(".definition").inner_text()
        at("#add-line").press("Space")
        expect(at("#extra-line")).to_be_visible()
        assert at(".definition").inner_text() == definition and output.inner_html() == initial
        for extended in (False, True):
            if extended:
                at("#extend").press("Space")
                expect(at(".definition")).to_contain_text(subtotal)
                expect(at(".inputs-view")).not_to_contain_text(subtotal)
            for index, count, hidden in ((0, 1, 0), (1, 2, 0), (2, 2, 1)):
                at("#fee-policy").select_option(str(index))
                expected = (f"変更 {count} 件 · 非表示 {hidden} 件" if prefix else
                            f"{count} change{'s' if count == 2 else ''} · {hidden} hidden")
                expect(at("#tour-count")).to_have_text(expected)
                for kind in ("flat", "tree", "markdown", "html", "json", "xml"):
                    at("#tour-format").select_option(kind)
                    text = output.inner_text()
                    assert price in text and "100" in text and "50" in text, kind
                    assert (shipping in text) == (index == 1), kind
                    assert (subtotal in text) == extended, kind
                    assert (("計算" if prefix else "Pricing") in text) == extended, kind
                    if kind in ("flat", "tree"):
                        # Numeric amounts and status labels must stay on one line at phone width.
                        # 狭い画面で金額や状態の途中に改行が入らないことを確認する。
                        assert output.locator("td:visible").evaluate_all("""cells => cells.every(cell => {
                            const range = document.createRange();
                            range.selectNodeContents(cell);
                            return new Set([...range.getClientRects()].map(r => Math.round(r.top))).size <= 1;
                        })"""), (prefix, kind, index)
                        fits(page)
                    elif kind == "json":
                        json.loads(output.locator("code").text_content())
                    elif kind == "xml":
                        ElementTree.fromstring(output.locator("code").text_content())
        at("#tour-format").select_option("flat")
        at("#extend").uncheck()
        at("#fee-policy").select_option("0")
        at("#add-line").uncheck()
        assert output.inner_html() == initial
        assert not page.evaluate("performance.getEntriesByType('resource').some(e => e.name.includes('/_framework/'))")
        page.set_viewport_size({"width": 1280, "height": 860})
        at(".learn summary").click()
        at(".learn a[href$='/adoption/']").click()
        page.wait_for_url(home + "docs/adoption/")
        fits(page)
        at("article a[href$='/quick-start/']").first.click()
        page.wait_for_url(quick)
        expect(at(".edition b")).to_contain_text("v" + RELEASE)
        expect(at("article pre code")).to_have_count(7)
        expect(at("article pre code").first).to_contain_text(
            f"--version {RELEASE} --source https://api.nuget.org/v3/index.json")
        expect(at(f"article a[href='https://www.nuget.org/packages/Immutive.StructuralView/{RELEASE}']")).to_have_count(1)
        expect(at("article pre code").nth(5)).to_contain_text("| Nodes / web / Port | 80 | 443 | Modified |")
        expect(at("article pre code").nth(5)).to_contain_text("| ノード / web / ポート | 80 | 443 | 変更 |")
        expect(at(f"article a[href$='Immutive.StructuralView.{RELEASE}.nupkg']")).to_have_count(1)
        for width in (1280, 320):
            page.set_viewport_size({"width": width, "height": 860})
            fits(page)
            assert at("article pre").evaluate_all("els => els.every(e => e.scrollWidth <= e.clientWidth + 1)")
        assert at(".edition a").evaluate("a => a.href") == base + "assets/FirstView.zip"
        at("article a[href$='package-usage/']").first.click()
        page.wait_for_url(home + "docs/package-usage/")
        expect(at(".edition b")).to_contain_text(version)
        if version == RELEASE:
            expect(at(".edition b")).to_contain_text("配布版" if prefix else "Release")
        else:
            expect(at(".edition b")).to_contain_text("開発版" if prefix else "Development")
        assert at(".edition a").evaluate("a => a.href") == quick
        expect(at("article a[href*='?case=48']")).to_have_count(1)
        page.goto(home + "docs/")
        assert at(".shortcuts a").first.evaluate("a => a.href") == quick
        paths = at(".guide-home ol").first.locator("a").evaluate_all("links => links.map(a => a.href)")
        assert len(set(paths)) == 3 and all(path.startswith(quick + "#") for path in paths)
        for path in paths:
            page.goto(path)
            expect(at("article h2:target")).to_be_in_viewport()
    print("Checked the three C# programs, copy, both matching rules and all six outputs in both languages.", flush=True)


def check_search(page, base):
    at = page.locator
    dialog, query, matches = at("#search"), at("#search input"), at("#search .matches a")
    for prefix, width, section in (("", 1280, "Filter by a nested field"), ("ja/", 375, "子の項目に条件を付ける")):
        page.set_viewport_size({"width": width, "height": 810})
        home = base + prefix
        page.goto(home + "docs/")
        at("[data-open-search]").first.click()
        expect(query).to_be_focused()
        expect(matches).to_have_count(4)
        query.fill(section)
        expect(matches.first.locator("strong")).to_have_text(section)
        target = matches.first.evaluate("a => a.href")
        assert target.startswith(home + "docs/selection/#")
        query.dispatch_event("keydown", {"key": "Enter", "isComposing": True})
        expect(dialog).to_be_visible()
        query.press("Enter")
        page.wait_for_url(target)
        expect(page.get_by_role("heading", name=section, exact=True)).to_be_in_viewport()
        page.keyboard.press("Control+k")
        query.fill("Structure")
        more = at("#search .matches button")
        expect(more).to_be_visible()
        count = matches.count()
        more.click()
        expect(matches.nth(count)).to_be_focused()
        for term, route in (("１７", "case=17"), ("case 7", "case=07"), ("例 9", "case=09"),
                            ("Example 1", "case=01"), ("利用例９", "case=09"), ("pricing", "workflow=pricing"),
                            ("StructureTree.RenderJson", "case=35"), ("StructurePath.GetHashCode", "workflow=audit")):
            query.fill(term)
            assert matches.first.evaluate("a => a.href") == home + "playground/?" + route, term
        assert dialog.evaluate("node => node.scrollWidth <= node.clientWidth")
        query.press("Enter")
        page.wait_for_url(home + "playground/?workflow=audit")
        expect(at("#workflow-audit")).to_have_attribute("aria-current", "true", timeout=60000)
        for case, en, ja in (("24", "Choose the columns to store", "保存する列"),
                             ("49", "Inspect individual changes", "変更を一件ずつ調べる")):
            page.goto(home + "docs/")
            page.keyboard.press("Control+k")
            query.fill(ja if prefix else en)
            expect(matches.first.locator("strong")).to_have_text(ja if prefix else en)
            query.press("Enter")
            heading = at("article :is(h2,h3):target")
            expect(heading).to_have_text(ja if prefix else en)
            target = page.url
            at(".lang").click()
            expect(heading).to_have_text(en if prefix else ja)
            at(".lang").click()
            expect(page).to_have_url(target)
            page.goto(target)
            expect(heading).to_be_in_viewport()
            at(f'article a[href*="?case={case}"]').last.click()
            expect(at("#case-value")).to_have_value("7" if case == "24" else "50", timeout=60000)
            fits(page)
            at("#case-guide").press("Enter")
            title = (en, ja) if case == "24" else ("Exclude a field from comparison or hide it on screen?",
                                                   "比較から外すか、表示だけで隠すか")
            expect(heading).to_have_text(title[bool(prefix)])
            expect(heading).to_be_in_viewport()
            fits(page)


def check_decisions(page, base):
    at = page.locator
    expected = json.loads((ROOT / "site/expected.json").read_text(encoding="utf-8"))
    for prefix, width, culture in (("", 1280, "en-US"), ("ja/", 360, "ja-JP")):
        page.set_viewport_size({"width": width, "height": 820})
        home = base + prefix
        for guide, case in (("keys", "48"), ("display", "49")):
            page.goto(home + "docs/" + guide + "/")
            if prefix:
                at(".guide-toggle").click()
                expect(at(".side [aria-current]")).to_be_focused()
                page.keyboard.press("Escape")
                expect(at(".guide-toggle")).to_be_focused()
                at(".local-toc summary").click()
                link = at(".local-toc a").last
                heading = link.evaluate("a => decodeURIComponent(a.hash)")
                link.click()
                expect(at(heading)).to_be_in_viewport()
                expect(at(".local-toc a").last).not_to_be_visible()
            first, second = at(".decision input").first, at(".decision input").last
            result = at(".decision-result:visible")
            expect(first).to_be_checked()
            expect(result).to_contain_text("100 → 50")
            if case == "49":
                expect(result).to_contain_text("変更 1 件" if prefix else "1 change")
            fits(page)
            first.press("ArrowRight")
            expect(second).to_be_checked()
            expect(result).to_contain_text("100 → 20" if case == "48" else ("変更 2 件" if prefix else "2 changes"))
            fits(page)
            at(".decision label").first.click()
            expect(first).to_be_checked()

            target = f"{home}playground/?case={case}"
            at(".decision + p a").click()
            expect(at("#case-value")).to_have_value("50", timeout=60000)
            expect(page).to_have_url(target + "&value=50")
            expect(at("#case-slider")).to_have_value("50")
            outcomes = expected[culture][case]
            exact_text(at("#case-result"), outcomes["33"].replace("100 → 33", "100 → 50"), target)
            at("#case-slider").fill("33")
            expect(at("#case-value")).to_have_value("33")
            at(f"#case-{case}").click()
            at("#examples-mode").click()
            expect(page).to_have_url(target + "&value=33")
            exact_text(at("#case-result"), outcomes["33"], target)
            other = base + ("" if prefix else "ja/") + f"playground/?case={case}&value=33"
            at(".lang").click()
            expect(page).to_have_url(other)
            expect(at("#case-value")).to_have_value("33", timeout=60000)
            translated = expected["en-US" if prefix else "ja-JP"][case]
            exact_text(at("#case-result"), translated["33"], other)
            at(".case-control button").click()
            expect(page).to_have_url(other.removesuffix("&value=33"))
            expect(at("#case-value")).to_have_value("7")
        page.goto(target + ("&value=0" if prefix else "&value=100"))
        expect(at("#case-value")).to_have_value("7", timeout=60000)
        expect(page).to_have_url(target)
    print("Checked both guide diagrams, keyboard navigation and shared example values.", flush=True)


def load_app(page, path):
    page.goto(path)
    expect(page.locator("#count")).to_be_visible(timeout=60000)
    timing = page.evaluate("""() => {
        const files = performance.getEntriesByType("resource").filter(e => e.name.includes("/_framework/"));
        return [Math.round(performance.now()), files.reduce((n, e) => n + e.encodedBodySize, 0)];
    }""")
    print(f"{path} first result observed at {timing[0]} ms, {timing[1]} framework bytes", flush=True)
    fits(page)
    expect(page.locator("#result [data-kind=Modified]")).to_have_count(2)
    expect(page.locator("#result [data-kind=Unchanged] td").first).to_have_text("100")
    expect(page.locator("#result [data-kind=Unchanged] td").nth(1)).to_have_text("100")


def check_startup(browser, base):
    # The recorded result is available before startup, without JavaScript and after failure.
    # 起動前、JavaScript 無効時、読み込み失敗時にも、同じ実行記録とソースを読める。
    for prefix in ("", "ja/"):
        home = base + prefix
        url = home + "playground/?case=48&value=50"
        viewport = {"width": 320, "height": 810}

        def recorded(page):
            example = page.locator("#static-example")
            expect(example.locator("h2")).to_contain_text("実行記録" if prefix else "Recorded")
            expect(example.locator("code")).to_have_text("ByKey(7) · ID 7 → 7 · 100 → 50\nByIndex(0) · ID 7 → 8 · 100 → 20")
            expect(example.locator("a[href$='/site/Scenarios/Case48.cs']")).to_have_count(1)
            assert example.locator(".primary").evaluate("a => a.href") == home + "docs/keys/"
            assert page.locator(".edition a").evaluate("a => a.href") == home + "docs/quick-start/"
            fits(page)

        static = browser.new_page(java_script_enabled=False, viewport=viewport)
        for guide in ("use-cases", "workflows"):
            static.goto(home + "docs/" + guide + "/")
            fits(static)
            table = static.locator(".table-scroll").filter(has=static.locator("a.try-it"))
            expect(table.locator("tbody tr").first.locator("td a code")).to_be_visible()
            assert table.evaluate("el => el.scrollWidth <= el.clientWidth"), static.url
        static.goto(home)
        verify_reports(static, bool(prefix))
        check_schema_sources(static, home, bool(prefix), scripts=False)
        static.locator(".customize summary").click()
        for key in ("attribute", "runtime", "extend"):
            static.locator(f"label[for=choose-{key}]").click()
            panel = static.locator("#code-" + key)
            expect(panel.locator("samp")).to_be_visible()
            expect(panel.locator(".copy-program")).to_be_hidden()
            expect(panel.locator(".full-code")).to_be_visible()
            expect(panel.locator(".setup")).to_be_visible()
        panel.locator(".full-code").click()
        expect(static.locator("article h2:target")).to_contain_text("拡張" if prefix else "Extend")
        fits(static)
        static.goto(url)
        expect(static.locator(".loading")).to_be_hidden()
        expect(static.locator("#blazor-error-ui")).to_be_hidden()
        expect(static.locator("noscript p")).to_contain_text("JavaScript")
        recorded(static)
        static.close()

        for selected in ("case=24", "case=49&value=50", "case=48&value=75", "workflow=audit"):
            deep = browser.new_page(viewport=viewport)
            pending = []
            script = "**/_framework/blazor.webassembly.*.js"
            deep.route(script, lambda route: pending.append(route), times=1)
            with deep.expect_request(script):
                deep.goto(home + "playground/?" + selected, wait_until="commit")
            expect(deep.locator(".loading")).to_be_visible()
            expect(deep.locator("#static-example .recording")).to_be_hidden()
            pending[0].abort()
            expect(deep.locator("#blazor-error-ui")).to_be_visible()
            expect(deep.locator("#static-example .recording")).to_be_hidden()
            expect(deep.locator('#static-example a[href$="docs/use-cases/"]')).to_be_visible()
            deep.close()

        broken = browser.new_page(viewport=viewport)
        delayed = []
        script = "**/_framework/blazor.webassembly.*.js"
        broken.route(script, lambda route: delayed.append(route), times=1)
        with broken.expect_request(script):
            broken.goto(url, wait_until="commit")
        expect(broken.locator(".loading")).to_be_visible()
        recorded(broken)
        request, = delayed
        request.abort()
        expect(broken.locator("#blazor-error-ui")).to_be_visible()
        expect(broken.locator("#blazor-error-ui")).to_contain_text("スクリプト" if prefix else "script")
        expect(broken.locator(".loading")).to_have_count(0)
        recorded(broken)
        broken.locator("#blazor-error-ui button").click()
        expect(broken.locator("#case-result")).to_contain_text("100 → 50", timeout=60000)
        expect(broken).to_have_url(url)
        expect(broken.locator("#static-example")).to_have_count(0)
        expect(broken.locator("#blazor-error-ui")).to_be_hidden()
        broken.close()

        unsupported = browser.new_page(viewport=viewport)
        unsupported.add_init_script("window.WebAssembly = undefined")
        unsupported.goto(url)
        expect(unsupported.locator("#blazor-error-ui")).to_be_visible()
        expect(unsupported.locator("#blazor-error-ui")).to_contain_text("WebAssembly")
        recorded(unsupported)
        unsupported.close()

        # A blocked runtime download can show Blazor's error UI without rejecting start().
        # 実行ファイルを取得できないと、start() が完了しないままエラーが表示されることがある。
        blocked = browser.new_page(viewport=viewport)
        native = "**/_framework/dotnet.native.*.wasm*"
        blocked.route(native, lambda route: route.abort())
        with blocked.expect_request(native):
            blocked.goto(url)
        alert = blocked.locator("#blazor-error-ui")
        expect(alert).to_be_visible(timeout=30000)
        expect(alert).to_contain_text("WebAssembly")
        expect(blocked.locator(".loading")).to_have_count(0)
        recorded(blocked)
        blocked.close()
    print("Verified recorded results, disabled scripts, missing WebAssembly and startup recovery.", flush=True)


def check_editor_touch(browser, base):
    touch = browser.new_page(has_touch=True, viewport={"width": 390, "height": 844}, is_mobile=True)
    try:
        load_app(touch, base + "playground/")
        root = touch.locator("#form-demo > .sv-editor")
        group = touch.locator("#group-demo")
        touch.locator("#editing-mode").tap()
        touch.locator(".lab-picker").select_option("address")
        group.locator(".sv-group-cell").first.tap()
        expect(group.locator(".sv-group-detail")).to_be_visible()
        group.locator(".sv-close-group").tap()
        touch.locator(".lab-picker").select_option("form")
        touch.locator("#auto-batch").tap()
        root.locator(".sv-tab").last.tap()
        expect(root.locator(".sv-changed")).to_have_count(2)
        root.locator(".sv-changed summary").first.tap()
        expect(root.locator(".sv-changed details span").first).to_be_visible()
        expect(root.get_by_role("textbox", name="Price", exact=False)).to_have_count(2)
        expect(root.get_by_role("button", name="Restore saved value")).to_have_count(2)
        fits(touch)
        root.locator(".sv-undo").first.tap()
        expect(root.locator(".sv-changed")).to_have_count(1)
        root.locator(".sv-reset").tap()
        expect(root.locator(".sv-changed")).to_have_count(0)
        touch.goto(base + "ja/docs/editing/")
        fits(touch)
        touch.locator("article a[href$='?edit=draft']").first.tap()
        expect(touch.locator("#draft-original")).to_have_text("1", timeout=60000)
        touch.locator("#draft-batch").tap()
        expect(touch.locator("#draft-total")).to_have_text("12")
        expect(touch.locator("#saved-total")).to_have_text("5")
        touch.locator("#draft-undo").tap()
        expect(touch.locator("#draft-total")).to_have_text("5")
        touch.locator("#draft-redo").tap()
        expect(touch.locator("#draft-total")).to_have_text("12")
        quantity = touch.locator("#draft-quantity")
        quantity.fill("0")
        quantity.blur()
        expect(touch.locator("#draft-feedback")).to_have_text("数量は1～999の範囲で指定してください。")
        expect(touch.locator("#draft-save")).to_be_disabled()
        expect(touch.locator("#saved-total")).to_have_text("5")
        quantity.fill("2")
        quantity.blur()
        touch.locator("#draft-save").tap()
        expect(touch.locator("#saved-total")).to_have_text("12")
        expect(touch.locator("#draft-redo")).to_be_disabled()
        fits(touch)
        touch.locator("#editing-guide").tap()
        expect(touch.locator("article h2:target")).to_have_text("同じキーを編集と比較に使う")
        touch.goto(base + "ja/playground/?edit=large")
        expect(touch.locator("#auto-large > button")).to_be_visible(timeout=60000)
        expect(touch.locator(".lab-picker")).to_have_value("large")
        fits(touch)
    finally:
        touch.close()


def check_report(page, root, language, *expected):
    with page.expect_download() as download:
        root.locator(".sv-report").click()
    file = download.value
    assert file.suggested_filename == "draft-changes.html"
    result = page.evaluate("""html => {
        const doc = new DOMParser().parseFromString(html, 'text/html');
        return [doc.documentElement.lang, doc.title, doc.querySelectorAll('script,img').length,
                [...doc.querySelectorAll('tbody tr')].map(row => [...row.cells].map(c => c.textContent))];
    }""", file.path().read_text(encoding="utf-8"))
    assert result[:3] == [language, "変更内容（確定前）" if language == "ja" else "Draft changes", 0]
    assert result[3] == root.locator(".sv-diff tbody tr").evaluate_all(
        "rows => rows.map(row => [...row.cells].map(c => c.textContent))")
    for text in expected:
        assert any(text in cell for row in result[3] for cell in row), text


def check_group_column(page):
    section = page.locator("#group-demo")
    page.locator("#lab-address").click()
    page.locator("#address-tools summary").click()
    root = section.locator(".sv-editor")
    buttons = root.locator(".sv-group-cell")
    detail = root.locator(".sv-group-detail")
    floor = detail.locator('[data-field$=":Floor"] input')
    mode = section.locator("#group-mode")
    expect(buttons).to_have_count(2)
    expect(buttons.first).to_contain_text("Tokyo · HQ")
    total = section.locator("#order-total")
    prices = root.locator('.sv-table [data-field$=":Price"] input')
    expect(total).to_have_text("50")
    section.locator("#order-sort").check()
    section.locator("#order-group").check()
    expect(buttons.first).to_contain_text("Osaka")
    expect(root.locator(".sv-row-group")).to_have_text(["Multiple", "Single"])
    expect(root.locator(".sv-save")).to_be_disabled()
    section.locator("#group-pages").check()
    expect(buttons).to_have_count(1)
    expect(total).to_have_text("50")
    section.locator(".order-add").last.click()
    expect(total).to_have_text("60")
    root.locator(".sv-next").click()
    expect(buttons).to_contain_text("Tokyo")
    expect(root.locator(".sv-row-group")).to_have_text("Multiple")
    root.locator(".sv-reset").click()
    section.locator("#group-pages").uncheck()
    minimum = section.locator("#order-min")
    minimum.fill("15")
    minimum.press("Tab")
    expect(total).to_have_text("40")
    expect(buttons).to_have_count(1)
    prices.fill("9")
    prices.press("Tab")
    expect(buttons).to_have_count(0)
    expect(total).to_have_text("0")
    expect(root.locator(".sv-save")).to_be_enabled()
    root.locator(".sv-review").click()
    expect(root.locator(".sv-diff tbody tr")).to_have_count(1)
    root.locator(".sv-diff button").click()
    expect(prices.last).to_be_focused()
    expect(prices.last).to_have_value("9")
    root.locator(".sv-all-rows").uncheck()
    root.locator(".sv-reset").click()
    minimum.fill("0")
    minimum.press("Tab")
    section.locator("#order-group").uncheck()
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    page.evaluate("navigator.clipboard.writeText('5\\n30')")
    root.locator(".sv-range summary").click()
    root.locator(".sv-range input").last.fill("2")
    root.locator(".sv-paste").click()
    expect(total).to_have_text("40")
    expect(buttons.first).to_contain_text("Tokyo")
    expect(prices.first).to_have_value("30")
    expect(prices.last).to_have_value("5")
    root.locator(".sv-range input").last.fill("1")
    root.locator(".sv-range summary").click()
    root.locator(".sv-reset").click()
    section.locator("#order-sort").uncheck()
    expect(total).to_have_text("50")
    root.locator(".sv-range summary").click()
    root.locator(".sv-range select").last.select_option("3")
    root.locator(".sv-paste").click()
    expect(root.locator("[role=status]")).to_have_text("Check range and access.")
    expect(root.locator(".sv-save")).to_be_disabled()
    root.locator(".sv-range summary").click()
    buttons.first.press("Enter")
    expect(detail.locator(".sv-close-group")).to_be_focused()
    since = detail.locator(".sv-since-open")
    expect(since).to_have_text("Changed since opening 0")
    paging = section.locator("#group-pages")
    paging.check()
    root.locator(".sv-next").click()
    expect(buttons).to_have_count(1)
    expect(buttons).to_contain_text("Osaka")
    expect(floor).to_have_value("2")
    floor.fill("0")
    floor.press("Tab")
    expect(root.locator(".sv-error")).to_contain_text("Choose a floor")
    detail.locator(".sv-close-group").click()
    root.locator(".sv-next").click()
    root.locator(".sv-error").click()
    expect(floor).to_be_focused()
    floor.fill("2")
    floor.press("Tab")
    root.locator(".sv-next").click()
    floor.fill("1e-")
    floor.press("Tab")
    expect(since).to_have_text("Changed since opening 1")
    expect(buttons).not_to_contain_text("1 error")
    expect(root.locator(".sv-summary")).to_contain_text("1 error")
    detail.locator(".sv-close-group").click()
    expect(buttons).to_contain_text("Tokyo")
    expect(buttons).to_be_focused()
    root.locator(".sv-next").click()
    root.locator(".sv-error").click()
    expect(floor).to_be_focused()
    expect(floor).to_have_value("1e-")
    expect(since).to_have_text("Changed since opening 0")
    expect(buttons).to_contain_text("Tokyo")
    floor.fill("4")
    floor.press("Tab")
    expect(since).to_have_text("Changed since opening 1")
    detail.locator(".sv-close-group").click()
    buttons.first.click()
    expect(since).to_have_text("Changed since opening 0")
    expect(detail.locator("fieldset legend")).to_contain_text("Building")
    expect(detail.locator("fieldset legend")).to_contain_text("1 changed")
    expect(buttons.first).to_contain_text("Tokyo · HQ")
    expect(buttons.first).to_contain_text("1 changed")
    expect(root.locator(".sv-summary")).to_have_text("1 changed · 0 errors")
    expect(root.locator(".sv-tab").first).to_contain_text("1 changed")
    root.locator(".sv-review").click()
    expect(root.locator(".sv-diff tbody tr")).to_have_count(1)
    root.locator(".sv-diff button").click()
    expect(floor).to_be_focused()
    floor.fill("1e-")
    floor.press("Tab")
    expect(buttons.first).to_contain_text("1 error")
    detail.locator(".sv-close-group").click()
    expect(buttons.first).to_be_focused()
    expect(root.locator(".sv-save")).to_be_disabled()
    root.locator(".sv-error").click()
    expect(floor).to_be_focused()
    expect(floor).to_have_value("1e-")
    floor.fill("4")
    floor.press("Tab")
    section.locator("#group-update").click()
    expect(buttons.first).to_contain_text("Kyoto · HQ")
    section.locator("#group-move").click()
    expect(buttons).to_contain_text("Osaka")
    expect(floor).to_have_value("4")
    detail.locator(".sv-close-group").click()
    expect(buttons).to_contain_text("Kyoto")
    expect(buttons).to_be_focused()
    buttons.click()
    paging.uncheck()
    expect(buttons).to_have_count(2)
    expect(buttons.last).to_contain_text("Kyoto · HQ")
    expect(floor).to_have_value("4")
    section.locator("#group-redact").check()
    expect(root).not_to_contain_text("HQ")
    expect(detail.locator('[data-field$=":Site"]')).to_have_count(0)
    mode.select_option("ReadOnly")
    expect(section.locator("#group-update")).to_be_disabled()
    expect(root.locator(".sv-save")).to_be_disabled()
    expect(floor).to_have_attribute("readonly", "")
    detail.locator(".sv-close-group").click()
    buttons.last.click()
    expect(detail.locator("input[readonly]")).to_have_count(2)
    mode.select_option("Disabled")
    expect(detail).to_have_count(0)
    expect(buttons.last).to_be_disabled()
    mode.select_option("Hidden")
    expect(buttons).to_have_count(0)
    expect(root).not_to_contain_text("Kyoto")
    mode.select_option("Editable")
    section.locator("#group-redact").uncheck()
    root.locator(".sv-reset").click()
    expect(buttons.first).to_contain_text("Tokyo · HQ")
    buttons.first.click()
    expect(floor).to_have_value("2")
    floor.fill("6")
    floor.press("Tab")
    root.locator(".sv-save").click()
    expect(detail).to_have_count(0)
    expect(root.locator(".sv-save")).to_be_disabled()
    buttons.first.click()
    site = detail.locator('[data-field$=":Site"]')
    site.locator("input").fill("Private")
    site.locator("input").press("Tab")
    expect(buttons.first).to_contain_text("Private")
    section.locator("#group-no-copy").check()
    expect(buttons.first).not_to_contain_text("Private")
    expect(site.locator("input")).to_have_value("Private")
    expect(site).not_to_have_attribute("title", "Before: HQ")
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    page.evaluate("navigator.clipboard.writeText('sentinel')")
    site.locator("input").press("Control+a")
    site.locator("input").press("Control+c")
    assert page.evaluate("navigator.clipboard.readText()") == "sentinel", "copy not blocked"
    root.locator(".sv-review").click()
    expect(root.locator(".sv-report")).to_be_disabled()
    root.locator(".sv-review").click()
    section.locator("#group-remove").click()
    expect(detail).to_have_count(0)
    expect(buttons).to_have_count(1)
    expect(buttons.first).to_contain_text("Osaka")
    root.locator(".sv-review").click()
    check_report(page, root, "en", "Removed")
    root.locator(".sv-review").click()
    root.locator(".sv-reset").click()
    section.locator("#group-no-copy").uncheck()
    add = section.locator("#group-add")
    add.click()
    expect(add).to_be_disabled()
    expect(buttons).to_have_count(3)
    expect(buttons.last).to_contain_text("Otsu")
    section.locator("#group-move").click()
    expect(buttons.last).to_contain_text("Tokyo")
    root.locator(".sv-review").click()
    check_report(page, root, "en", "[9] Added", "[7] Moved")
    page.locator("#auto-ja").check()
    check_report(page, root, "ja", "[9] 追加", "[7] 移動")
    page.locator("#auto-ja").uncheck()
    root.locator(".sv-review").click()
    section.locator("#group-remove").click()
    expect(buttons).to_have_count(2)
    for action in ("move", "remove", "update"):
        expect(section.locator("#group-" + action)).to_be_disabled()
    root.locator(".sv-reset").click()
    expect(add).to_be_enabled()


def check_grid_shortcuts(page, root, first, last):
    """Select a real 2x2 range, then use the browser's native clipboard events."""
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    first.evaluate("e => e.scrollIntoView({block:'center'})")
    a, b = first.bounding_box(), last.bounding_box()
    page.mouse.move(a["x"] + 12, a["y"] + 12)
    page.mouse.down()
    page.mouse.move(b["x"] + 12, b["y"] + 12, steps=12)
    page.mouse.up()
    expect(root.locator("[data-sv-selected]")).to_have_count(4)
    page.keyboard.press("Control+c")
    expect(root.locator(".sv-selection")).to_have_text("Copied")
    return page.evaluate("navigator.clipboard.readText()").replace("\r", "")


def paste_cells(page, text):
    page.evaluate("s => navigator.clipboard.writeText(s)", text)
    page.keyboard.press("Control+v")


def check_pages(page):
    at = page.locator
    at("#lab-large").click()
    at("#auto-large > button").click()
    root = at("#auto-large .sv-editor")
    rows = root.locator(".sv-table tbody tr")
    expect(rows).to_have_count(50, timeout=30000)
    first = rows.first.locator('[data-field$=":Price"] input')
    last = rows.last.locator('[data-field$=":Price"] input')
    expect(first).to_have_value("1")
    second_quantity = rows.nth(1).locator('[data-field$=":Quantity"] input')
    assert check_grid_shortcuts(page, root, first, second_quantity) == "1\t1\n2\t1"
    paste_cells(page, "12\t3\r\n8\t4\r\n")
    expect(first).to_have_value("12")
    expect(second_quantity).to_have_value("4")
    expect(rows.first.locator('[data-field$=":Total"]')).to_contain_text("36")
    root.locator(".sv-reset").click()
    first.click()
    page.keyboard.press("Shift+ArrowRight")
    expect(root.locator("[data-sv-selected]")).to_have_count(2)
    paste_cells(page, "31\n42")
    expect(first).to_have_value("31")
    expect(rows.nth(1).locator('[data-field$=":Price"] input')).to_have_value("42")
    root.locator(".sv-reset").click()
    first.click()
    page.keyboard.press("Shift+ArrowRight")
    page.keyboard.press("Shift+ArrowDown")
    expect(root.locator("[data-sv-selected]")).to_have_count(4)
    paste_cells(page, "9")
    expect(first).to_have_value("9")
    expect(second_quantity).to_have_value("1")
    expect(rows.nth(1).locator('[data-field$=":Price"] input')).to_have_value("2")
    root.locator(".sv-reset").click()
    first.click()
    paste_cells(page, "12\t3\n8\tx")
    expect(root.locator("[role=status]")).to_contain_text("Nothing pasted")
    expect(first).to_have_value("1")
    expect(second_quantity).to_have_value("1")
    expect(root.locator(".sv-save")).to_be_disabled()
    last.click()
    paste_cells(page, "1\n2")
    expect(root.locator(".sv-selection")).to_contain_text("Check the range")
    expect(last).to_have_value("50")
    page.keyboard.press("Escape")
    expect(root.locator("[data-sv-selected]")).to_have_count(0)
    at("#large-query").check()
    expect(first).to_have_value("10000", timeout=30000)
    expect(root.locator(".sv-pages input")).to_have_attribute("max", "100")
    first.fill("4")
    first.press("Tab")
    expect(first).to_have_value("9999", timeout=30000)
    expect(rows).to_have_count(50)
    root.locator(".sv-review").click()
    check_report(page, root, "en", "10000", "4")
    root.locator(".sv-diff button").click()
    expect(last).to_be_focused(timeout=30000)
    expect(last).to_have_value("4")
    expect(root.locator(".sv-pages input")).to_have_value("200")
    root.locator(".sv-reset").click()
    root.locator(".sv-all-rows").uncheck()
    at("#large-query").uncheck()
    root.locator(".sv-pages input").fill("1")
    root.locator(".sv-pages input").press("Tab")
    expect(first).to_have_value("1")
    first.fill("8")
    first.press("Tab")
    expect(root.locator(".sv-summary")).to_contain_text("1 changed")
    root.locator(".sv-next").click()
    expect(first).to_have_value("51")
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    root.locator(".sv-range summary").click()
    root.locator(".sv-copy").click()
    expect(root.locator("[role=status]")).to_have_text("Copied")
    assert page.evaluate("navigator.clipboard.readText()") == "51"
    page.evaluate("navigator.clipboard.writeText('52')")
    root.locator(".sv-paste").click()
    expect(first).to_have_value("52")
    rows.first.locator(".sv-undo").click()
    expect(first).to_have_value("51")
    root.locator(".sv-prev").click()
    expect(first).to_have_value("8")
    number = root.locator(".sv-pages input")
    number.fill("200")
    number.press("Tab")
    expect(last).to_have_value("10000")
    last.fill("1e-")
    last.press("Tab")
    expect(root.locator(".sv-error")).to_have_count(1)
    root.locator(".sv-prev").click()
    expect(first).to_have_value("9901")
    expect(root.locator(".sv-save")).to_be_disabled()
    root.locator(".sv-error").click()
    expect(last).to_be_focused(timeout=15000)
    expect(last).to_have_value("1e-")
    root.locator(".sv-review").click()
    expect(root.locator(".sv-report")).to_be_disabled()
    root.locator(".sv-review").click()
    last.fill("9000")
    last.press("Tab")
    expect(root.locator(".sv-summary")).to_contain_text("2 changed")
    root.locator(".sv-only").check()
    expect(rows).to_have_count(2)
    expect(first).to_have_value("8")
    expect(last).to_have_value("9000")
    root.locator(".sv-review").click()
    expect(root.locator(".sv-diff tbody tr")).to_have_count(2)
    check_report(page, root, "en", "9000")
    root.locator(".sv-review").click()
    root.locator(".sv-only").uncheck()
    expect(number).to_have_value("200")
    at("#auto-reject").check()
    root.locator(".sv-save").click()
    expect(root.locator("[role=status]")).to_have_text("Save rejected")
    expect(last).to_have_value("9000")
    expect(root.locator(".sv-summary")).to_contain_text("2 changed")
    at("#auto-reject").uncheck()
    root.locator(".sv-save").click()
    expect(root.locator("[role=status]")).to_have_text("Saved")
    expect(root.locator(".sv-save")).to_be_disabled()
    last.fill("10")
    last.press("Tab")
    root.locator(".sv-reset").click()
    expect(last).to_have_value("9000")
    # The preceding save set parcel 10000 to 9000. The highest prices now belong to 9999 and 9998.
    number.fill("1")
    number.press("Tab")
    at("#large-query").check()
    expect(first).to_have_value("9999", timeout=30000)
    tracked = at("#parcel-id")
    tracked.fill("9999")
    tracked.press("Tab")
    total = at("#parcel-total")
    expect(total).to_have_text("9999")
    region = root.locator(".sv-range")
    if not region.locator("input").last.is_visible():
        region.locator("summary").click()
    region.locator("input").last.fill("2")
    page.evaluate("navigator.clipboard.writeText('31\\n42')")
    root.locator(".sv-paste").click()
    expect(first).to_have_value("9997", timeout=30000)
    expect(total).to_have_text("31")
    at("#parcel-add").click()
    expect(total).to_have_text("62")
    end = root.locator('[data-field$=":End"] input')
    end.fill("5")
    end.press("Tab")
    expect(root.locator(".sv-error")).to_have_count(2, timeout=30000)
    expect(root.locator(".sv-save")).to_be_disabled()
    end.fill("20")
    end.press("Tab")
    expect(root.locator(".sv-save")).to_be_enabled(timeout=30000)
    at("#parcel-lock").check()
    expect(at("#parcel-add")).to_be_disabled()
    expect(root.locator(".sv-save")).to_be_disabled(timeout=30000)
    expect(first).to_have_attribute("readonly", "")
    at("#parcel-lock").uncheck()
    root.locator(".sv-review").click()
    expect(root.locator(".sv-diff tbody tr")).to_have_count(3)
    check_report(page, root, "en", "9999", "9998", "31", "42")
    at("#auto-ja").check()
    check_report(page, root, "ja", "9999", "9998", "31", "42")
    at("#auto-ja").uncheck()
    at("#auto-reject").check()
    root.locator(".sv-save").click()
    expect(root.locator("[role=status]")).to_have_text("Save rejected")
    expect(total).to_have_text("62")
    at("#auto-reject").uncheck()
    root.locator(".sv-save").click()
    expect(root.locator(".sv-save")).to_be_disabled()
    at("#parcel-add").click()
    expect(total).to_have_text("93")
    root.locator(".sv-reset").click()
    expect(total).to_have_text("62")
    tracked.fill("9998")
    tracked.press("Tab")
    expect(total).to_have_text("42")
    expect(first).to_have_value("9997")


def check_virtual_catalog(page):
    at = page.locator
    at("#lab-virtual").click()
    at("#vc-load").click()
    first = at("#vc-units-1")
    expect(first).to_have_value("1", timeout=30000)
    assert at("#vc-scroll input").count() < 300
    expect(at("#vc-sku-1")).to_have_attribute("readonly", "")
    at("#vc-allow").check()
    at("#vc-sku-1").fill("p00002")
    expect(at("#vc-sku-2")).to_have_attribute("aria-invalid", "true")
    expect(at("#vc-save")).to_be_disabled()
    at("#vc-sku-1").fill("Box")
    at("#vc-pick-1").check()
    first.fill("-")
    scroll = at("#vc-scroll")
    scroll.evaluate("e => e.scrollTop = e.scrollHeight")
    expect(at("#vc-pick-10000")).to_be_visible(timeout=15000)
    expect(first).to_have_count(0)
    at("#vc-error").click()
    expect(first).to_be_focused(timeout=15000)
    expect(first).to_have_value("-")
    expect(at("#vc-pick-1")).to_be_checked()
    first.fill("6")
    expect(at("#vc-total")).to_have_text("10005")
    scroll.evaluate("e => e.scrollTop = e.scrollHeight")
    at("#vc-pick-10000").check()
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    at("#vc-copy").click()
    expect(at("#virtual-catalog [role=status]")).to_have_text("Copied")
    assert page.evaluate("navigator.clipboard.readText()").replace("\r", "") == "Box\t6\nP10000\t1"
    at("#vc-pick-10000").uncheck()
    at("#vc-return").click()
    expect(first).to_be_focused(timeout=15000)
    at("#vc-replace").click()
    at("#vc-return").click()
    expect(at("#vc-sku-10001")).to_be_focused(timeout=15000)
    expect(at("#vc-sku-10001")).to_have_value("Box")
    expect(at("#vc-total")).to_have_text("10000")
    at("#vc-save").click()
    expect(at("#virtual-catalog [role=status]")).to_have_text("Saved")


def check_comparison_editor(page):
    at = page.locator
    at("#lab-compare").click()
    view, basis = at("#ce-view"), at("#ce-base")
    rows = at("#ce-table tbody tr")
    price = at("#ce-1")
    view.select_option("7")
    at("#ce-store").click()
    status = at("#compare-edit [role=status]")
    expect(status).to_contain_text("Selection saved")
    view.select_option("2")
    at("#ce-remove").check()
    at("#ce-load").click()
    expect(status).to_contain_text("no longer valid")
    expect(view).to_have_value("2")
    at("#ce-remove").uncheck()
    at("#ce-deny").check()
    at("#ce-load").click()
    expect(status).to_contain_text("unavailable")
    expect(price).to_have_count(0)
    at("#ce-deny").uncheck()
    at("#ce-load").click()
    expect(view).to_have_value("7")
    expect(at("#ce-4")).to_have_value("1")
    price.fill("8")
    price.press("Tab")
    expect(rows).to_have_count(1)
    basis.select_option("standard")
    expect(rows).to_have_count(0)
    expect(at("#ce-save")).to_be_enabled()
    at("#ce-deny").check()
    expect(at("#ce-save")).to_be_disabled()
    expect(price).to_have_count(0)
    at("#ce-deny").uncheck()
    at("#ce-save").click()
    basis.select_option("start")
    expect(rows).to_have_count(1)
    price.fill("-")
    price.press("Tab")
    expect(at("#ce-invalid")).to_be_visible()
    expect(at("#ce-download")).to_have_count(0)
    basis.select_option("defaults")
    at("#ce-reset").click()
    expect(price).to_have_value("8")
    expect(rows).to_have_count(3)
    at("#ce-file").set_input_files({"name": "other.csv", "mimeType": "text/csv", "buffer": b"7,12,2,1"})
    expect(basis).to_have_value("file")
    expect(rows).to_have_count(1)
    expect(rows.locator("td").first).to_have_text("12")
    with page.expect_download() as download:
        at("#ce-download").click()
    html = download.value.path().read_text(encoding="utf-8")
    assert "Local file" in html and "Parcel 7" in html and "Price, Quantity, Fee" in html
    basis.select_option("saved")
    expect(rows).to_have_count(0)
    expect(at("#ce-save")).to_be_disabled()


def check_app(page, base):
    page.set_viewport_size({"width": 1366, "height": 900})
    load_app(page, base + "playground/")
    at = page.locator

    def edit(selector, value):
        at(selector).fill(value)
        at(selector).press("Tab")

    at("#editing-mode").click()
    expect(at("#lab-draft")).to_have_attribute("aria-current", "page")
    expect(at("#draft-undo")).to_be_disabled()
    expect(at("#draft-redo")).to_be_disabled()
    expect(at("#draft-undo")).to_have_accessible_name("Undo last edit")
    expect(at("#draft-redo")).to_have_accessible_name("Redo edit")
    at("#lab-local").click()
    desktop = at("#windows-editor")
    desktop.locator("summary").click()
    expect(desktop).to_contain_text("FormsEditor.Create(session")
    expect(desktop).to_contain_text("WpfEditor.Create(session")
    expect(desktop).to_contain_text("FormsGrid.Create(session")
    expect(desktop).to_contain_text("WpfGrid.Create(session")
    expect(desktop).to_contain_text("PasteSelection(")
    desktop.locator("summary").click()
    check_group_column(page)
    check_pages(page)
    check_comparison_editor(page)
    check_virtual_catalog(page)
    at("#lab-draft").click()
    at("#draft-batch").click()
    expect(at("#draft-total")).to_have_text("12")
    expect(at("#draft-original")).to_have_text("1")
    expect(at("#draft-diff")).to_contain_text("2 of 2")
    expect(at("#saved-total")).to_have_text("5")
    edit("#draft-quantity", "0")
    expect(at("#draft-feedback")).to_have_text("Quantity must be between 1 and 999.")
    expect(at("#draft-save")).to_be_disabled()
    expect(at("#saved-total")).to_have_text("5")
    edit("#draft-quantity", "2")
    expect(at("#draft-save")).to_be_enabled()
    edit("#draft-quantity", "-")
    expect(at("#draft-save")).to_be_disabled()
    expect(at("#draft-total")).to_have_text("12")
    at("#draft-reset").click()
    expect(at("#draft-total")).to_have_text("5")
    edit("#draft-quantity", "3")
    at("#draft-save").click()
    expect(at("#draft-original")).to_have_text("3")
    expect(at("#saved-total")).to_have_text("15")
    expect(at("#draft-diff")).to_have_text("No changes to save")
    expect(at("#draft-total")).to_have_text("15")
    expect(at("#draft-undo")).to_be_disabled()
    at("#draft-batch").click()
    expect(at("#draft-total")).to_have_text("24")
    at("#draft-undo").click()
    expect(at("#draft-total")).to_have_text("15")
    at("#draft-redo").click()
    expect(at("#draft-total")).to_have_text("24")
    edit("#draft-quantity", "12")
    at("#draft-tools summary").click()
    at("#draft-remote").check()
    at("#draft-check").click()
    expect(at("#draft-status")).to_have_text("Insufficient stock")
    expect(at("#draft-save")).to_be_disabled()
    edit("#draft-quantity", "7")
    expect(at("#draft-status")).to_have_text("Check required")
    at("#draft-check").click()
    expect(at("#draft-status")).to_have_text("Available")
    expect(at("#draft-save")).to_be_enabled()
    at("#draft-external").click()
    expect(at("#draft-save")).to_be_disabled()
    expect(at("#draft-quantity")).to_have_value("7")
    at("#draft-reload").click()
    expect(at("#draft-quantity")).to_have_value("4")
    expect(at("#draft-original")).to_have_text("4")
    expect(at("#draft-undo")).to_be_disabled()
    at("#draft-remote").uncheck()
    # Exercise the OS clipboard in Chromium. This does not exercise Excel itself.
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    at("#lab-grid").click()
    products = at("#product-grid")
    at("#grid-sample-copy").click()
    expect(at("#grid-result")).to_contain_text("Sample copied")
    at("#price-1-7").click()
    page.keyboard.press("Control+v")
    expect(at("#grid-sum")).to_have_text("22")
    at("#lab-draft").click()
    at("#lab-grid").click()
    expect(at("#grid-sum")).to_have_text("22")
    at("#grid-reset").click()
    at("#grid-rules summary").click()
    assert check_grid_shortcuts(page, products, at("#fee-1-8"), at("#price-1-7")) == "5\t1\n4\t2"
    paste_cells(page, "7\t2\n8\t3")
    expect(at("#grid-result")).to_contain_text("Nothing pasted")
    expect(at("#price-1-7")).to_have_value("5")
    expect(at("#grid-sum")).to_have_text("16")
    at("#price-1-7").click()
    page.keyboard.press("Shift+ArrowRight")
    paste_cells(page, "7\t2")
    expect(at("#grid-sum")).to_have_text("19")
    at("#grid-reset").click()
    at("#grid-copy").uncheck()
    at("#price-1-7").click()
    page.keyboard.press("Shift+ArrowRight")
    page.evaluate("navigator.clipboard.writeText('sentinel')")
    page.keyboard.press("Control+c")
    expect(products.locator(".sv-selection")).to_contain_text("Check the range")
    assert page.evaluate("navigator.clipboard.readText()") == "sentinel"
    at("#grid-copy").check()
    at("#grid-manual summary").click()
    pad = at("#grid-clipboard")

    def paste_range(text):
        page.evaluate("s => navigator.clipboard.writeText(s)", text)
        pad.press("Control+v")

    def read_range():
        pad.press("Control+c")
        return page.evaluate("navigator.clipboard.readText()").replace("\r\n", "\n")

    expect(at("#grid-sum")).to_have_text("16")
    assert read_range() == "5\t1"
    paste_range("8\t2")
    expect(at("#grid-result")).to_contain_text("Nothing pasted")
    expect(at("#price-1-7")).to_have_value("5")
    expect(at("#fee-1-7")).to_have_value("1")
    expect(at("#grid-sum")).to_have_text("16")
    paste_range("7\t2")
    expect(at("#grid-result")).to_have_text("Pasted")
    expect(at("#grid-detail")).to_have_value("7")
    expect(at("#grid-sum")).to_have_text("19")
    edit("#grid-detail", "-")
    expect(at("#price-1-7")).to_have_value("-")
    expect(at("#grid-sum")).to_have_text("19")
    at("#grid-mode").select_option("Hidden")
    expect(pad).to_have_count(0)
    expect(at("#grid-sum")).to_have_count(0)
    at("#grid-mode").select_option("Editable")
    expect(at("#grid-detail")).to_have_value("-")
    at(".grid-error").first.click()
    expect(at("#price-1-7")).to_be_focused()
    at("#grid-reset").click()
    if not pad.is_visible():
        at("#grid-manual summary").click()
    at("#grid-all").click()
    assert read_range() == "5\t1\n4\t2\n3\t1"
    paste_range("6\t1\n5\t2\n8\t2")
    expect(at("#grid-result")).to_contain_text("Nothing pasted")
    expect(at("#grid-sum")).to_have_text("16")
    paste_range("6\t1\n5\t2\n7\t2")
    expect(at("#grid-sum")).to_have_text("23")
    at("#grid-next").click()
    expect(at("#price-2-7")).to_have_value("7")
    at("#grid-mode").select_option("ReadOnly")
    expect(at("#grid-save")).to_be_disabled()
    assert read_range() == "6\t1\n5\t2\n7\t2"
    at("#grid-copy").uncheck()
    expect(at("#grid-clipboard[data-tsv]")).to_have_count(0)
    at("#grid-mode").select_option("Disabled")
    expect(pad).to_be_disabled()
    at("#grid-mode").select_option("Editable")
    at("#grid-copy").check()
    at("#grid-reset").click()
    at("#grid-columns").select_option("price")
    paste_range("8")
    expect(at("#fee-1-7[readonly]")).to_have_count(1)
    at("#grid-reset").click()
    at("#grid-columns").select_option("both")
    at("#grid-limit").uncheck()
    paste_range("8\t2")
    expect(at("#grid-sum")).to_have_text("20")
    at("#grid-reset").click()
    at("#grid-limit").check()
    at("#grid-express").check()
    expect(at("#grid-save")).to_be_disabled()
    expect(at("#grid-carrier option[value=Ground]")).to_have_count(0)
    at(".grid-error").first.click()
    expect(at("#grid-carrier")).to_be_focused()
    at("#grid-carrier").select_option("Air")
    expect(at("#grid-save")).to_be_enabled()
    paste_range("6\t11")
    expect(at("#grid-result")).to_contain_text("Invalid value")
    expect(at("#grid-sum")).to_have_text("16")
    at("#grid-reset").click()
    at("#grid-duplicate").click()
    expect(at("#grid-sum")).to_have_text("22")
    expect(at("#price-1-100")).to_be_focused()
    at("#grid-revert").click()
    expect(at("#grid-sum")).to_have_text("16")
    page.context.clear_permissions()
    # Generated editor. Inspect inputs via stable schema placements, independent of language.
    at("#lab-form").click()
    form = at("#form-demo > .sv-editor")
    tabs = form.locator(".sv-tab")
    price = form.locator('[data-field$=":Price"]').first
    value = price.locator("input")
    end = form.locator('[data-field$=":End"] input')
    note = form.locator('[data-field$=":Note"]')
    fee = form.locator('[data-field$=":Fee"] input')

    def enter(control, text):
        control.fill(text)
        control.press("Tab")

    expect(fee).to_have_value("1.23456789")
    at("#auto-round").check()
    expect(fee).to_have_value("1.235")
    expect(form.locator(".sv-save")).to_be_disabled()
    enter(fee, "1.2349")
    expect(form.locator(".sv-changed")).to_have_count(1)
    form.locator(".sv-review").click()
    expect(form.locator(".sv-diff")).to_contain_text("1.23456789")
    expect(form.locator(".sv-diff")).to_contain_text("1.2349")
    check_report(page, form, "en", "1.23456789", "1.2349")
    form.locator(".sv-review").click()
    form.locator(".sv-reset").click()
    at("#auto-round").uncheck()
    expect(fee).to_have_value("1.23456789")
    enter(end, "10")
    expect(form.locator(".sv-error")).to_have_count(2)
    expect(form.locator(".sv-error").first).to_contain_text("End must follow start")
    at("#auto-ja").check()
    expect(form.locator(".sv-error").first).to_contain_text("終了は開始より後に指定してください")
    at("#auto-ja").uncheck()
    tabs.nth(1).click()
    form.locator(".sv-error").filter(has_text="End ·").click()
    expect(end).to_be_focused()
    form.locator(".sv-reset").click()
    literal = "<img src=x> & <script>1</script>"
    enter(note.locator("input"), literal)
    form.locator(".sv-review").click()
    check_report(page, form, "en", literal)
    form.locator(".sv-review").click()
    enter(note.locator("input"), "")
    expect(note.locator("details span")).to_have_text("Box")
    note.locator(".sv-null").click()
    expect(note.locator(".sv-null")).to_be_disabled()
    note.locator(".sv-empty").click()
    expect(note.locator(".sv-null")).to_be_enabled()
    note.locator(".sv-undo").click()
    tabs.nth(1).click()
    expect(value).to_have_value("5")
    enter(value, "5.00")
    expect(form.locator(".sv-changed")).to_have_count(0)
    enter(value, "1e-")
    expect(value).to_have_attribute("aria-invalid", "true")
    page.wait_for_function("() => !window.dispatchEvent(new Event('beforeunload', {cancelable: true}))", timeout=5000)
    at("#auto-template").check()
    at("#auto-layout").check()
    at("#auto-ja").check()
    at("#auto-de").check()
    form.locator(".sv-error").click()
    expect(price.locator(".sv-price input")).to_be_focused()
    expect(value).to_have_value("1e-")
    expect(form.locator(".sv-save")).to_be_disabled()
    enter(value, "1,25e1")
    expect(price.locator("details span")).to_have_text("5")
    at("#auto-accent").check()
    expect(form.locator(".sv-outline")).to_have_count(1)
    at("#auto-units").check()
    expect(value).to_have_value("1250")
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    form.locator(".sv-range summary").click()
    form.locator(".sv-copy").click()
    expect(form.locator("[role=status]")).to_have_text("コピーしました")
    assert page.evaluate("navigator.clipboard.readText()") == "1250"
    page.evaluate("navigator.clipboard.writeText('1350')")
    form.locator(".sv-paste").click()
    expect(value).to_have_value("1350")
    page.evaluate("navigator.clipboard.writeText('1250')")
    form.locator(".sv-paste").click()
    expect(value).to_have_value("1250")
    page.context.clear_permissions()
    at("#auto-access").select_option("ReadOnly")
    expect(price.locator("input[readonly]")).to_have_count(1)
    expect(price.locator(".sv-price")).to_have_count(0)
    at("#auto-access").select_option("Hidden")
    expect(form.locator('[data-field$=":Price"]')).to_have_count(0)
    expect(form.locator(".sv-save")).to_be_disabled()
    form.locator(".sv-review").click()
    expect(form.locator(".sv-diff tbody tr")).to_have_count(0)
    expect(form.locator(".sv-report")).to_be_disabled()
    form.locator(".sv-review").click()
    at("#auto-access").select_option("Editable")
    at("#auto-units").uncheck()
    at("#auto-template").uncheck()
    expect(value).to_have_value("12,5")
    form.locator(".sv-only").check()
    expect(form.locator(".sv-table tbody tr")).to_have_count(1)
    form.locator(".sv-review").click()
    expect(form.locator(".sv-diff")).to_contain_text("12,5")
    check_report(page, form, "ja", "12,5")
    form.locator(".sv-review").click()
    form.locator(".sv-only").uncheck()
    price.locator(".sv-undo").click()
    expect(value).to_have_value("5")
    at("#auto-batch").click()
    expect(form.locator(".sv-outline")).to_have_count(2)
    form.locator(".sv-save").click()
    expect(form.locator(".sv-outline")).to_have_count(0)
    expect(value).to_have_value("7")
    enter(value, "9")
    price.locator(".sv-undo").click()
    expect(value).to_have_value("7")
    expect(form.locator(".sv-save")).to_be_disabled()
    at("#lab-options").click()
    mini = at("#auto-minimal")
    mini.locator('[data-field$=":Insured"] input').check()
    mini.locator('[data-field$=":Service"] select').select_option("Priority")
    enter(mini.locator('[data-field$=":Days"] input'), "0")
    mini.locator('[data-field$=":Handling"] input').last.check()
    expect(mini.locator('[data-field$=":Handling"] input:checked')).to_have_count(2)
    expect(mini.locator(".sv-changed")).to_have_count(4)
    mini.locator(".sv-reset").click()
    expect(mini.locator(".sv-changed")).to_have_count(0)
    at("#order-mode").click()
    expect(at("#price-7")).to_have_value("50")
    expect(at("#selection-code")).to_contain_text("lines.ByKey(7)")
    at("#changes").check()
    expect(at("#result tbody tr")).to_have_count(2)
    at("#changes").uncheck()
    at("#labels").select_option("ja-JP")
    at("#numbers").select_option("de-DE")
    expect(at("#result")).to_contain_text("配送・送料")
    expect(at("#result")).to_contain_text("1.500,50")
    expect(at("[data-kind=Modified] .chip").first).to_have_text("変更")
    expect(at("[data-kind=Unchanged] .chip")).to_have_text("変更なし")
    at("#hide").check()
    expect(at("#hidden")).to_have_text("1 hidden")
    expect(at("#result")).not_to_contain_text("送料")
    at("#hide").uncheck()
    at("#view-Render").click()
    at("#layout").select_option("Tree")
    expect(at("#result table")).to_contain_text("単価")
    at("#view-Markdown").click()
    expect(at("#result pre")).to_contain_text("&#160;単価")
    at("#layout").select_option("Grouped")
    at("#view-HTML").click()
    expect(at("#result pre")).to_contain_text("<h3>明細</h3>")
    at("#view-JSON").click()
    blocks = json.loads(at("#result code").text_content())["blocks"]
    assert any(block.get("text") == "明細" for block in blocks)
    assert "1.500,50" in str(blocks)
    at("#view-XML").click()
    xml = ElementTree.fromstring(at("#result code").text_content())
    assert xml.tag == "report" and "明細" in [h.text for h in xml.findall("heading")]
    assert "1.500,50" in list(xml.itertext())
    at("#hide").check()
    assert "1.500,50" not in at("#result code").text_content()
    at("#hide").uncheck()
    at("#view-Render").click()
    expect(at("#result h3").first).to_be_visible()
    at("#view-Compare").click()
    expect(at("#runs")).to_have_text("1")
    expect(at("#lookups")).to_have_text("0 lookups")
    at("#amounts").check()
    expect(at("#lookups")).to_have_text("1 lookup")
    at("#reset").click()
    at("#save-name").fill("Original")
    at("#save").click()
    at("#scope").select_option("All")
    at("#select-qty").check()
    expect(at("#selection-code")).to_contain_text("lines.All()")
    expect(at("#result")).to_contain_text("Quantity")
    at("#save-name").fill("With quantity")
    at("#save").click()
    expect(at("#saved-list option")).to_have_count(2)
    at("#reset").click()
    page.reload()
    expect(at("#saved-list option")).to_have_count(2, timeout=60000)
    at("#restore").click()
    expect(at("#scope")).to_have_value("All")
    expect(at("#select-qty")).to_be_checked()
    at("#saved-list").select_option("1")
    at("#restore").click()
    expect(at("#select-qty")).not_to_be_checked()
    expect(at("#scope")).to_have_value("ByKey")
    edit("#key", "99")
    expect(at("[data-kind=Missing]")).to_contain_text("99")
    at("#scope").select_option("Filtered")
    expect(at("#result")).to_contain_text("Lines / 7 / Unit price")
    expect(at("#save")).to_be_enabled()
    edit("#minimum", "101")
    expect(at("#result")).not_to_contain_text("Unit price")
    at("#save").click()
    expect(at("#saved-list option")).to_have_count(3)
    expect(at(".inputs details")).to_have_count(0)
    at("#scope").select_option("All")
    at("#restore").click()
    expect(at("#minimum")).to_have_value("101")
    at("#delete").click()
    expect(at("#saved-list option")).to_have_count(2)
    at("#saved-list").select_option("1")
    at("#restore").click()
    edit("#price-7", "75")
    expect(at("#count")).to_have_text("3 changes")
    expect(at("#result")).to_contain_text("150")
    at("#before").click()
    edit("#qty-7", "4")
    expect(at("#result")).to_contain_text("400")
    at("#after").click()
    edit("#shipping", "1200")
    expect(at("#count")).to_have_text("2 changes")
    edit("#qty-7", "-1")
    expect(at(".inputs [role=alert]")).to_be_visible()
    expect(at("#qty-7")).to_have_value("2")
    at("#reset").click()
    at("#add").click()
    expect(at("#price-9")).to_be_visible()
    at("#save").click()
    expect(at("#saved-list option")).to_have_count(3)
    at("#before").click()
    at("#add").click()
    expect(at("#price-9")).to_be_visible()
    expect(at("[data-kind=Added], [data-kind=Removed]")).to_have_count(0)
    at("#remove-9").click()
    at("#add").click()
    expect(at("#price-10")).to_be_visible()
    at("#after").click()
    at("#add").click()
    expect(at("#price-10")).to_be_visible()
    at("#reset").click()
    at("#reverse").click()
    expect(at("#scope")).to_have_value("EntireOrder")
    expect(at("[data-kind=Reordered]")).to_contain_text("8 → 7")
    at("#add").click()
    expect(at("[data-kind=Added]").first).to_contain_text("9")
    expect(at("[data-kind=Reordered] td").nth(1)).to_have_text("8 → 7")
    at("#remove-8").click()
    expect(at("[data-kind=Removed]").first).to_contain_text("8")
    at("#reset").click()
    for field in ["fee", "price", "subtotal"]:
        at("#select-" + field).uncheck()
    expect(at("#count")).not_to_be_visible()
    expect(at("#save")).to_be_disabled()
    at("#select-fee").check()
    expect(at("#count")).to_have_text("1 change")
    for remaining in (2, 1, 0):
        at("#delete").click()
        expect(at("#saved-list option")).to_have_count(remaining)

    page.set_viewport_size({"width": 375, "height": 812})
    load_app(page, base + "ja/playground/")
    expect(at("#saved-list")).to_have_count(0)
    expect(at("#count")).to_have_text("2 件の変更")
    expect(at("#result")).to_contain_text("配送・送料")
    at("#labels").select_option("en-US")
    expect(at("#result")).to_contain_text("Shipping fee")
    expect(at("[data-kind=Modified] .chip").first).to_have_text("Modified")
    edit("#price-7", "75")
    expect(at("#count")).to_have_text("3 件の変更")
    at(".jump").click()
    expect(at("#output")).to_be_in_viewport()
    at("#view-Render").click()
    at("#layout").select_option("Tree")
    fits(page)
    at(".menu").click()
    at("#primary a").nth(1).click()
    page.wait_for_url(base + "ja/docs/")
    expect(at("article")).to_be_visible()


def check_members(page, base):
    for prefix, width in (("", 1366), ("ja/", 375)):
        page.set_viewport_size({"width": width, "height": 900})
        page.goto(base + prefix + "docs/public-types/")
        at = page.locator
        at("#api-name").fill("StructurePath.GetHashCode")
        expect(at("#playground-api li:visible")).to_have_count(1)
        assert at("#playground-api li:visible .try-it").first.evaluate("link => link.href") == (
            base + prefix + "playground/?workflow=audit")
        at("#api-name").fill("StructureChangeKind.Reordered")
        expect(at("#playground-api li:visible a[href$='?workflow=changes']")).to_have_count(1)
        at("#api-name").fill("IStructureValueVisitor.Enter")
        expect(at("#playground-api li:visible a[href$='?case=38']")).to_have_count(1)
        at("#members summary").click()
        at("#member-name").fill("RenderJson")
        expect(at("#members li:visible")).to_have_count(4)
        assert at("#members li:visible .try-it").first.evaluate("link => link.href") == (
            base + prefix + "playground/?case=35")
        at("#member-kind").select_option("none")
        expect(at("#members li:visible")).to_have_count(0)
        at("#member-kind").select_option("sample")
        at("#member-name").fill("StructureTree RenderJson")
        expect(at("#members li:visible")).to_have_count(1)
        fits(page)


def exact_text(locator, expected, context):
    # Playwright's string matcher folds whitespace, including line breaks in code and reports.
    # コードとレポートの改行や空白も含めて比較し、最初に違う行を示す。
    actual = locator.text_content().replace("\r\n", "\n")
    for line, (want, got) in enumerate(zip_longest(expected.split("\n"), actual.split("\n")), 1):
        if want != got:
            raise AssertionError(f"{context} line {line}\nExpected {want!r}\nReceived {got!r}")


def check_picker(page, home, culture, expected, files, revision, all_inputs, *, workflow=False):
    route, query, project = (("workflows", "workflow", "examples/Workflows") if workflow else
                             ("use-cases", "case", "site/RunExamples"))
    at = page.locator
    page.goto(f"{home}docs/{route}/")
    ja = culture == "ja-JP"
    source_base = f"{REPOSITORY}/blob/{revision}/"
    urls = {key: f"{home}playground/?{query}={key}" for key in files}
    links = at("article .try-it")
    targets = links.evaluate_all("links => links.map(link => link.href)")
    wanted, found = Counter(urls.values()), Counter(targets)
    if wanted != found:
        raise AssertionError(f"{page.url} missing links {wanted - found}, unexpected links {found - wanted}")
    expect(at("#search")).to_have_attribute("data-revision", revision)
    catalog_url = home + ("workflows.json" if workflow else "examples.json") + "?v=" + revision
    with page.expect_response(catalog_url, timeout=60000) as received:
        links.first.click()

    # Rebuild the labels from source, even when checking Pages from a clean checkout.
    # 公開版を検査するときも、手元のビルド済みファイルには依存せず原稿と照合する。
    catalog = received.value.json()
    if workflow:
        recorded = {item["Key"]: item["Results"] for item in catalog}
        items = workflow_entries(ROOT, revision, ja, recorded)
        if checkpoints({culture: recorded})[culture] != {key: expected[key] for key in files}:
            raise ValueError(f"Unexpected recorded workflow results at {catalog_url}")
    else:
        items = entries(ROOT, revision, ja)
    if catalog != items:
        raise ValueError(f"Catalog at {catalog_url} differs from the source at {revision}")
    items = {item.get("Key", f"{n:02}"): item for n, item in enumerate(items, 1)}
    expect(at("#example-title")).to_be_visible(timeout=60000)
    expect(page).to_have_url(targets[0])
    expect(at(".case-list button")).to_have_count(len(files))
    number, slider = at("#case-value"), at("#case-slider")
    for key, path in files.items():
        context = f"{culture} {query}={key}"
        button = at(f"#workflow-{key}" if workflow else f"#case-{int(key)}")
        button.click()
        expect(at("#case-guide")).to_have_attribute("href", items[key]["Guide"])
        expect(button).to_have_attribute("aria-current", "true")
        expect(page).to_have_url(urls[key])
        for selector, field in (("#example-title", "Title"), ("label[for=case-value]", "Input"),
                                (".case-detail section:first-child > p:first-of-type", "Hint")):
            exact_text(at(selector), items[key][field], f"{context} {field}")
        if workflow:
            expect(at(".case-detail section:first-child h3")).to_have_text("記録した実行結果" if ja else "Recorded result")
        expect(at("#case-source")).to_have_attribute("href", source_base + path.as_posix())
        source = (ROOT / path).read_text(encoding="utf-8")
        for prompt in ("// Input:", "// Try:"):
            if source.startswith(prompt):
                source = source.partition("\n")[2]
        exact_text(at("#case-code"), source.lstrip(), f"{context} {path}")

        # Exercise both controls and wait for the other one to reflect each edit.
        # 数値欄とスライダーを両方操作し、もう一方にも値が反映されてから結果を読む。
        outcomes = expected[key]
        assert outcomes["7"].strip() and outcomes["33"].strip() and outcomes["7"] != outcomes["33"], context
        for value in ("7", "33"):
            if value == "33":
                if culture == "en-US":
                    number.fill(value)
                    number.press("Tab")
                else:
                    slider.fill(value)
            expect(number).to_have_value(value)
            expect(slider).to_have_value(value)
            expect(page).to_have_url(urls[key] + ("&value=33" if value == "33" else ""))
            exact_text(at("#case-result"), outcomes[value], f"{context} input={value} result")
            command = f"dotnet run --project {project} -c Release -f net10.0 -- {key} {value} {culture}"
            exact_text(at(".local-run code"), command, f"{context} input={value} command")
        if key == "35" and culture == "en-US":
            expect(at("#case-result")).to_contain_text("<column>Item</column>")
            expect(at("#case-result")).to_contain_text("<report>")
            expect(at("#case-result")).to_contain_text('"blocks"')
        if all_inputs is not None:
            check_slider(page, context, all_inputs[key])
    inputs = "inputs 1–99" if all_inputs is not None else "7 and 33"
    print(f"{culture} · checked {len(files)} {route} at {inputs}.", flush=True)
    return [[key, url, items[key]["Title"]] for key, url in urls.items()]


def check_examples(page, base, revision, full):
    at = page.locator
    expected = json.loads((ROOT / "site/expected.json").read_text(encoding="utf-8"))
    queries = {}
    matrix = results() if full else {}
    if full:
        verify_results(matrix, expected)
    cases = {p.stem[4:]: p.relative_to(ROOT) for p in sorted((ROOT / "site/Scenarios").glob("Case*.cs"))}
    folder = Path("examples/Workflows")
    workflows = {key: folder / f"{name}.cs" for key, name in workflow_registry(ROOT / folder).items()}
    for culture, prefix, width in (("en-US", "", 1366), ("ja-JP", "ja/", 375)):
        page.set_viewport_size({"width": width, "height": 900})
        mismatch = expected[culture].keys() ^ (cases.keys() | workflows.keys())
        if mismatch:
            raise AssertionError(f"{culture} examples differ from site/expected.json: {sorted(mismatch)}")
        home = base + prefix
        inputs = matrix.get(culture)
        queries[home] = check_picker(page, home, culture, expected[culture], cases, revision, inputs)
        queries[home] += check_picker(page, home, culture, expected[culture], workflows, revision, inputs, workflow=True)

    # A shared workflow URL must open the same example in the other language.
    # 言語を変えても、共有した URL と同じ実務例を初期値で開く。
    at("#workflow-pricing").click()
    at(".lang").click()
    page.wait_for_url(base + "playground/?workflow=pricing")
    expect(at("#workflow-pricing")).to_have_attribute("aria-current", "true", timeout=60000)
    exact_text(at("#case-result"), expected["en-US"]["pricing"]["7"], "en-US pricing after language switch")
    fits(page)
    page.set_viewport_size({"width": 1366, "height": 900})
    at("#examples-mode").click()
    at("#case-filter").fill("RenderJson")
    expect(at("#case-35")).to_be_visible()
    at("#case-35").click()
    at(".lang").click()
    page.wait_for_url(base + "ja/playground/?case=35")
    page.set_viewport_size({"width": 375, "height": 812})
    title = next(title for key, _, title in queries[base + "ja/"] if key == "35")
    expect(at("#example-title")).to_have_text(title, timeout=60000)
    expect(at("#case-result")).to_contain_text("<column>項目</column>")
    fits(page)
    page.wait_for_function("""() => {
        const active = document.querySelector('.case-list [aria-current="true"]');
        const item = active.getBoundingClientRect(), list = active.parentElement.getBoundingClientRect();
        return item.top >= list.top - 1 && item.bottom <= list.bottom + 1;
    }""")
    at("#case-filter").fill("RenderJson")
    at("#next-case").click()
    expect(at("#case-filter")).to_have_value("")
    expect(at("#case-code")).to_contain_text("namespace Scenarios.Case36")
    at("#order-mode").click()
    expect(at("#count")).to_have_text("2 件の変更")
    at("#price-7").fill("73")
    at("#price-7").press("Tab")
    at("#examples-mode").click()
    expect(at("#case-code")).to_contain_text("namespace Scenarios.Case36")
    at("#workflows-mode").click()
    at("#workflow-pricing").click()
    exact_text(at("#case-result"), expected["ja-JP"]["pricing"]["7"], "ja-JP pricing after tab switch")
    at("#examples-mode").click()
    expect(at("#case-code")).to_contain_text("namespace Scenarios.Case36")
    at(".skip").focus()
    at(".skip").press("Enter")
    page.wait_for_url(base + "ja/playground/?case=36#main")
    at("#order-mode").click()
    expect(at("#price-7")).to_have_value("73")
    print("Checked example, workflow, order and language switches.")
    return queries


def verify(base, *, full=False):
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if base == PAGES:
        check_published(revision)
    failures = []
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=os.environ.get("CHROMIUM_PATH"))
        page = browser.new_page(locale="en-US", viewport={"width": 1440, "height": 900})
        page.on("pageerror", lambda error: failures.append(str(error)))
        page.on("response", lambda r: failures.append(f"{r.status} {r.url}") if r.status >= 400 else None)
        page.on("console", lambda msg: failures.append(msg.text) if msg.type == "error" else None)
        check_guides(page, base)
        check_app(page, base)
        check_editor_touch(browser, base)
        check_members(page, base)
        queries = check_examples(page, base, revision, full)
        check_search(page, base)
        check_decisions(page, base)
        check_first_visit(page, base)
        if full:
            for home, examples in queries.items():
                check_search_targets(page, home, examples, fits)

        # A late or missing navigation script must never make the next save overwrite earlier entries.
        # ナビゲーションの読み込みが遅れても、利用例から注文に戻った後の保存で前の設定を失わない。
        offline = browser.new_page()
        offline.on("pageerror", lambda error: failures.append(str(error)))
        offline.route("**/assets/site.js*", lambda route: route.abort())
        offline.goto(base + "playground/")
        expect(offline.locator("#save")).to_be_enabled(timeout=60000)
        offline.locator("#save-name").fill("Keep")
        offline.locator("#save").click()
        expect(offline.locator("#saved-list option")).to_have_count(1)
        offline.goto(base + "playground/?case=35")
        expect(offline.locator("#example-title")).to_be_visible(timeout=60000)
        offline.locator("#order-mode").click()
        offline.locator("#save").click()
        expect(offline.locator("#saved-list option")).to_have_count(2)
        expect(offline.locator("#saved-list option").first).to_contain_text("Keep")
        # Retry the first visit even when the catalog failed before we knew its first key.
        # 一覧の先頭キーが分かる前に通信が失敗しても、再読み込みで実務例に戻る。
        offline.route("**/workflows.json*", lambda route: route.abort(), times=1)
        offline.locator("#workflows-mode").click()
        expect(offline.get_by_text("Could not load the examples. Reload to retry.")).to_be_visible()
        expect(offline).to_have_url(base + "playground/?workflow=")
        offline.reload()
        expect(offline.locator("#example-title")).to_be_visible(timeout=60000)
        expect(offline.locator(".case-list button").first).to_have_attribute("aria-current", "true")
        offline.close()

        check_startup(browser, base)
        browser.close()
    if failures:
        raise RuntimeError("\n".join(failures))
    print("Playground, search and guide navigation passed.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--full", action="store_true", help="Also check all inputs, search destinations and guide widths.")
    modes.add_argument("--published", action="store_true", help="Run standard checks on GitHub Pages at the current HEAD.")
    args = parser.parse_args()
    if args.published:
        verify(PAGES)
    else:
        with serve() as base:
            verify(base, full=args.full)

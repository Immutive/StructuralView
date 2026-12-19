"""One navigation tree for both languages. IDs match the names of the source guides."""

from pathlib import Path
import re


def quick_start_version():
    guide = (Path(__file__).resolve().parents[1] / "docs/quick-start.md").read_text(encoding="utf-8")
    version, = re.findall(r"--version (\d+\.\d+\.\d+) --source", guide)
    return version


RELEASE = quick_start_version()
# The quick start stands on its own. Customization guides are optional.
# 入門は属性とリソースの例だけで完結する。用途に合わせた指定は必要なときに読む。
QUICK_START = ("quick-start", f"Quick start · v{RELEASE}", f"属性で試す · v{RELEASE}")
SECTIONS = [
    ("Start here", "初めて試す", [
        ("", "Guide index", "ガイド一覧"),
        QUICK_START,
    ]),
    ("Customize a view", "用途に合わせる", [
        ("schema-sources", "Choose how to build a schema", "スキーマの作り方を選ぶ"),
        ("concepts", "Explore different views", "図で見方を変える"),
        ("first-schema", "Select and extend fields", "項目を選んで拡張する"),
        ("package-usage", "Track elements by ID", "要素を ID で追う"),
    ]),
    ("Design & adoption", "設計と導入の判断", [
        ("adoption", "Is it a fit?", "導入を検討する"),
        ("design", "Data, schemas and views", "入力と見方を分ける"),
        ("competitors", "Compare implementations", "他の実装と比べる"),
        ("benchmarks", "Measure performance", "性能を測る"),
        ("price-sharing", "Measure value reuse", "値の再利用を測る"),
    ]),
    ("Set up & define fields", "導入とスキーマの定義", [
        ("overview", "Install the package", "パッケージを追加する"),
        ("views", "Fields and values", "項目の定義と値の違い"),
        ("separate-projects", "Use a separate assembly", "モデルとアプリを分ける"),
        ("type-rules", "Set type and field rules", "型と項目に規則を指定する"),
        ("extensions", "Extend a schema", "スキーマを拡張する"),
        ("bulk-pricing", "Share calculations", "計算項目を共有する"),
    ]),
    ("Select & compare", "選択と比較", [
        ("selection", "Select fields", "項目を選ぶ"),
        ("keys", "Match by key", "キーで照合する"),
        ("sequences", "Match by position", "位置で照合する"),
        ("filters", "Filter elements", "要素を絞り込む"),
        ("tree", "Explore the tree", "ツリーをたどる"),
        ("price-recovery", "Detect error recovery", "エラーからの回復を調べる"),
    ]),
    ("Display & export", "表示と出力", [
        ("display", "Display a comparison", "比較結果を表示する"),
        ("display-defaults", "Translate and format", "項目を翻訳して書式を変える"),
        ("collection-display", "Label elements", "要素に表示名を付ける"),
        ("rendering", "Export a report", "レポートを出力する"),
    ]),
    ("Save & upgrade", "保存と移行", [
        ("restart", "Restore a selection", "選択を復元する"),
        ("selection-parts", "Store selections in parts", "選択を分けて保存する"),
        ("stable-ids", "Keep IDs stable", "項目の ID を固定する"),
        ("compatibility", "Check compatibility", "互換性を確認する"),
        ("upgrade-0.2", "Upgrade from v0.1", "v0.1 からの移行"),
    ]),
    ("Examples & API", "実例と API", [
        ("public-types", "Public API", "公開 API"),
        ("use-cases", "Interactive examples", "利用場面と実行例"),
        ("workflows", "End-to-end examples", "実務に沿った例"),
        ("generator", "Source generator", "ソース生成器"),
        ("generated-shapes", "Nested types & flags", "入れ子の型とフラグ"),
    ]),
    ("Verification", "検証と配布", [
        ("verification", "Run the checks", "検証手順"),
        ("distribution", "Verify a package", "配布ファイルの検証"),
        ("combination-tests", "Combination tests", "組み合わせ検査"),
        ("quality", "Ordering & display checks", "順序と表示の検査"),
        ("assurance", "Quality assurance", "品質保証"),
    ]),
]


def guides(ja):
    for en, jp, pages in SECTIONS:
        for key, english, japanese in pages:
            yield "docs/" + (key + "/" if key else ""), japanese if ja else english, jp if ja else en


EXTRA_GUIDES = {
    "skills/structuralview/SKILL.md": "docs/separate-projects/",
    "src/StructuralView.Generator/README.md": "docs/generator/",
    "benchmarks/README.md": "docs/benchmarks/",
    "benchmarks/price-sharing.md": "docs/price-sharing/",
    "benchmarks/Competitors/README.md": "docs/competitors/",
    "site/Playground/README.md": "playground/",
}


def sources(root: Path) -> dict[str, str]:
    """Map each English and Japanese source to a site directory, excluding old bookmarks."""
    return guide_routes((root / "docs").glob("*.md"), lambda name: (root / name).is_file())


def guide_routes(documents, exists):
    """Resolve the same pages from a working tree or a Git file listing."""
    guides = dict(EXTRA_GUIDES)
    for file in sorted(documents):
        if file.name.endswith(".en.md"):
            continue
        stem = file.stem.removesuffix(".ja")
        guides[f"docs/{stem}.md"] = "docs/" if stem == "README" else f"docs/{stem}/"

    routes = {}
    for source, route in guides.items():
        japanese = source.removesuffix(".md") + ".ja.md"
        present = exists(source), exists(japanese)
        if not any(present):
            continue
        if not all(present):
            missing, target = (japanese, "ja/" + route) if present[0] else (source, route)
            raise ValueError(f"Missing translation for {target}. Restore {missing}.")
        if route in routes.values():
            raise ValueError(f"Duplicate site directory {route}")
        routes[source] = route
        routes[japanese] = "ja/" + route
    return routes


# Register only setup that a reader must perform elsewhere to run a snippet.
# 自分のページ内で完結する手順や補足は、必須の準備として登録しない。
PREPARATION = {"first-schema": "quick-start", "selection-parts": "quick-start"}
# Keep these outbound links in the introductory guides. The two indexes own the return links.
# 入門から試せる例。戻り先は利用例と実務例の表で指定する。
EXAMPLE_GUIDES = {14: "extensions", 16: "first-schema", 24: "selection-parts",
                  35: "rendering", 48: "keys", 49: "display"}


def validate_paths(keys, preparation):
    if len(keys) != len(set(keys)):
        raise ValueError("Duplicate guide in navigation.")
    if [key for key, _, _ in SECTIONS[0][2]] != ["", QUICK_START[0]] or QUICK_START[0] in preparation:
        raise ValueError("The quick start must stand on its own.")
    for key in preparation:
        seen = set()
        while key in preparation:
            if key in seen:
                raise ValueError(f"Circular preparation at {key}.")
            seen.add(key)
            key = preparation[key]
        if not (seen | {key}).issubset(keys):
            raise ValueError(f"Unknown guide in preparation for {seen}.")


def outline(text):
    # Check section boundaries as well as the code. A missing heading can shift the entire translation.
    # 節の脱落やコードの節をまたぐ移動で、以後の対訳がずれるのを防ぐ。
    pattern = r"^```([^\n]*)\n(.*?)^```[ \t]*$|^(#{1,6}) "
    return [level or (lang, code) for lang, code, level in re.findall(pattern, text, re.M | re.S)
            if level or lang != "text"]


def check_guides(root):
    paths = {route: source for source, route in sources(root).items() if route.startswith(("docs/", "ja/docs/"))}
    keys = [key for _, _, group in SECTIONS for key, _, _ in group]
    validate_paths(keys, PREPARATION)
    expected = {prefix + route for prefix in ("", "ja/") for route, _, _ in guides(False)}
    if paths.keys() != expected:
        raise ValueError(f"Check guide registration: {sorted(paths.keys() ^ expected)}")
    for number, key in EXAMPLE_GUIDES.items():
        for prefix in ("", "ja/"):
            guide = root / paths[f"{prefix}docs/{key}/"]
            link = f"https://immutive.github.io/StructuralView/{prefix}playground/?case={number}"
            if not re.search(re.escape(link) + r"[&)]", guide.read_text(encoding="utf-8")):
                raise ValueError(f"Missing link to case {number} in {guide}.")
    for key, (route, _, _) in zip(keys, guides(False), strict=True):
        files = [root / paths[prefix + route] for prefix in ("", "ja/")]
        a, b = (file.read_text(encoding="utf-8") for file in files)
        if outline(a) != outline(b):
            raise ValueError(f"{route}: match heading levels and keep examples under corresponding headings.")
        if key in PREPARATION:
            for text, suffix in ((a, ".md"), (b, ".ja.md")):
                target = PREPARATION[key] + suffix
                if f"]({target}#" not in text:
                    raise ValueError(f"{route}: link to the required setup section in {target}.")
    print(f"Checked registration, prerequisites and translated outlines for {len(keys)} guide pairs.", flush=True)


if __name__ == "__main__":
    check_guides(Path(__file__).resolve().parents[1])

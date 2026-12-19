"""英語を標準にし、片方だけが変わった場合に検出する。"""
from pathlib import Path
import re
from tempfile import TemporaryDirectory
import unittest
from xml.etree import ElementTree as ET

from verify_docs import anchors, check_pair, check_navigation


class BilingualTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.page = self.root / "docs/sequences.md"
        self.page.parent.mkdir()
        self.other = self.page.with_suffix(".ja.md")
        self.example = "```csharp\nConsole.WriteLine(7);\n```\n```text\n7\n```\n```sh\ndotnet run\n```\n"
        self.original = "# Arrays\n[日本語](sequences.ja.md)\n" + self.example
        self.page.write_text(self.original, encoding="utf-8")
        self.translation = "# 配列\n[English](sequences.md)\n" + self.example

    def test_pair(self):
        with self.assertRaisesRegex(RuntimeError, "sequences.ja.md"):
            check_pair(self.page)
        self.other.write_text(self.translation, encoding="utf-8")
        check_pair(self.page)
        for before, after in (("sequences.md", "other.md"), ("WriteLine(7)", "WriteLine(8)"),
                              ("\n7\n", "\n8\n"), ("dotnet run", "dotnet build"), (self.example, "")):
            self.other.write_text(self.translation.replace(before, after), encoding="utf-8")
            with self.subTest(before=before), self.assertRaises(RuntimeError):
                check_pair(self.page)

    def test_selection_diagram_is_translated_but_output_is_shared(self):
        page = self.page.with_name("selection.md")
        other = page.with_suffix(".ja.md")
        page.write_text("[日本語](selection.ja.md)\n```text\nPrice\n```\n" + self.example, encoding="utf-8")
        translation = "[English](selection.md)\n```text\n単価\n```\n" + self.example
        other.write_text(translation, encoding="utf-8")
        check_pair(page)
        other.write_text(translation.replace("\n7\n", "\n8\n"), encoding="utf-8")
        with self.assertRaisesRegex(RuntimeError, "期待値"):
            check_pair(page)

    def test_key_attribute_is_taken_from_the_runnable_order(self):
        docs = Path(__file__).resolve().parents[1] / "docs"
        for suffix in (".md", ".ja.md"):
            def snippets(file):
                text = (docs / (file + suffix)).read_text(encoding="utf-8")
                return re.findall(r"^```csharp\n(.*?)^```$", text, re.MULTILINE | re.DOTALL)

            model, = [code for code in snippets("keys") if "[property: StructureSchemaKey]" in code]
            self.assertIn('[GenerateStructureSchema("orders")]', model)
            self.assertIn(model, snippets("package-usage")[0])

    def test_language_switches(self):
        self.other.write_text(self.translation, encoding="utf-8")
        self.page.write_text(self.original.replace("日本語", "English"), encoding="utf-8")
        with self.assertRaisesRegex(RuntimeError, "日本語"):
            check_pair(self.page)
        self.page.write_text(self.original, encoding="utf-8")
        self.other.write_text(self.translation.replace("English", "日本語"), encoding="utf-8")
        with self.assertRaisesRegex(RuntimeError, "English"):
            check_pair(self.page)

    def test_referenced_examples(self):
        self.page.write_text(self.original + "[Example](../examples/A.cs)", encoding="utf-8")
        self.other.write_text(self.translation + "[例](../examples/B.cs)", encoding="utf-8")
        with self.assertRaisesRegex(RuntimeError, "参照先"):
            check_pair(self.page)
        self.other.write_text(self.translation + "[例](../examples/A.cs)", encoding="utf-8")
        check_pair(self.page)

    def test_navigation_must_work_in_each_language(self):
        home = self.root / "README.md"
        japanese = self.root / "README.ja.md"
        home.write_text("[日本語](README.ja.md) [Arrays](docs/sequences.md)", encoding="utf-8")
        self.other.write_text(self.translation, encoding="utf-8")
        pages = [home, japanese, self.page, self.other]
        japanese.write_text("[English](README.md)", encoding="utf-8")
        with self.assertRaisesRegex(RuntimeError, "README.ja.md"):
            check_navigation(self.root, pages)
        japanese.write_text("[English](README.md) [配列](docs/sequences.ja.md)", encoding="utf-8")
        check_navigation(self.root, pages)

    def test_guide_and_figure_stay_in_the_same_language(self):
        for ext in ("md", "svg", "gif"):
            self.page.with_name(f"order.{ext}").touch()
            self.page.with_name(f"order.ja.{ext}").touch()
            english = self.original + f"[Order](order.{ext})"
            japanese = self.translation + f"[注文](order.ja.{ext})"
            self.page.write_text(english, encoding="utf-8")
            self.other.write_text(japanese, encoding="utf-8")
            check_pair(self.page)
            for path, wrong in ((self.page, english.replace("(order.", "(order.ja.")),
                                (self.other, japanese.replace("(order.ja.", "(order."))):
                good = path.read_text(encoding="utf-8")
                path.write_text(wrong, encoding="utf-8")
                with self.subTest(path=path, ext=ext), self.assertRaisesRegex(RuntimeError, "言語"):
                    check_pair(self.page)
                path.write_text(good, encoding="utf-8")

    def test_type_coverage(self):
        page = self.page.with_name("public-types.md")
        other = page.with_suffix(".ja.md")
        page.write_text("[日本語](public-types.ja.md)\n| Comparison | 01, 02 | `Item`, `Item<,>` |", encoding="utf-8")
        table = "[English](public-types.md)\n| 比較 | 01・02 | `Item`、`Item<,>` |"
        other.write_text(table, encoding="utf-8")
        check_pair(page)
        for before, after in (("02", "03"), ("Item<,>", "Item<>"), ("比較", "選択")):
            other.write_text(table.replace(before, after), encoding="utf-8")
            with self.subTest(before=before), self.assertRaises(RuntimeError):
                check_pair(page)


class GuideEntryTests(unittest.TestCase):
    root = Path(__file__).resolve().parents[1]
    tagline = "Define once. View anywhere."

    def test_tagline(self):
        project = self.root / "src/StructuralView"
        description = ET.parse(project / "StructuralView.csproj").findtext(".//Description", "")
        with self.subTest(field="Description"):
            self.assertTrue(description.startswith(self.tagline + " "))
        pages = [folder / name for folder in (self.root, self.root / "docs")
                 for name in ("README.md", "README.ja.md")]
        for page in [*pages, project / "README.md"]:
            with self.subTest(page=page):
                title, lead, *_ = page.read_text(encoding="utf-8").split("\n\n")
                self.assertTrue(title.startswith("# "))
                self.assertEqual(lead, f"**{self.tagline}**")

    def test_site_links(self):
        for name, locale in (("README.md", ""), ("README.ja.md", "ja/")):
            site = f"https://immutive.github.io/StructuralView/{locale}"
            for page in (self.root / name, self.root / "docs" / name):
                links = re.findall(r"\]\(([^)\s]+)\)", page.read_text(encoding="utf-8"))
                for path in ("", "playground/", "docs/"):
                    with self.subTest(page=page, path=path):
                        self.assertIn(site + path, links)

    def test_overview(self):
        for locale in ("", ".ja"):
            with self.subTest(locale=locale):
                name = f"README{locale}.md"
                intro = (self.root / name).read_text(encoding="utf-8")
                index = (self.root / "docs" / name).read_text(encoding="utf-8")
                self.assertIn(f"](docs/{name})", intro)
                self.assertIn(f"](overview{locale}.md)", index)
                overview = (self.root / "docs" / f"overview{locale}.md").read_text(encoding="utf-8")
                locale_path = "ja/" if locale else ""
                prefix = f"https://immutive.github.io/StructuralView/{locale_path}docs/overview/#"
                targets = set(re.findall(re.escape(prefix) + r"([^)]+)\)", intro))
                required = ({"公開版を追加する", "ソースからパッケージを作る"} if locale else
                            {"install-the-published-version", "build-the-package-from-source"})
                self.assertFalse(required - targets)
                self.assertFalse(targets - anchors(overview))
                self.assertNotIn("```csharp", intro)
                self.assertIn("```csharp", overview)
                install, = re.findall(r"^```sh\n(.*?)^```", intro, re.M | re.S)
                self.assertIn("dotnet package add Immutive.StructuralView ", install)
                self.assertIn(f"```sh\n{install}```", overview)

    def test_release_installation_uses_the_same_published_version_in_both_languages(self):
        for suffix in (".md", ".ja.md"):
            quick = (self.root / ("docs/quick-start" + suffix)).read_text(encoding="utf-8")
            version, = re.findall(r"--version (\d+\.\d+\.\d+) --source", quick)
            package = "Immutive.StructuralView"
            for name in ("README", "docs/overview", "docs/quick-start"):
                with self.subTest(page=name + suffix):
                    page = (self.root / (name + suffix)).read_text(encoding="utf-8")
                    self.assertIn(f"](https://www.nuget.org/packages/{package}/{version})", page)
                    if name == "docs/quick-start":
                        self.assertIn(f"--version {version} --source https://api.nuget.org/v3/index.json\n", page)
                    else:
                        self.assertIn(f"\ndotnet package add {package} --version {version}\n", page)

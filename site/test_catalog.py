"""Keep both guide indexes, the source files and the compiled registry in step."""
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from catalog import entries, link_examples, link_workflows, workflows


class CatalogTests(unittest.TestCase):
    def setUp(self):
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        self.cases = self.root / "site/Scenarios"
        self.cases.mkdir(parents=True)
        (self.root / "tests/Orders").mkdir(parents=True)
        (self.root / "tests/Orders/Check.cs").touch()
        (self.root / "docs").mkdir()
        for suffix in (".md", ".ja.md"):
            (self.root / ("docs/use-cases" + suffix)).write_text("".join(
                f"| {n} | Title {n} | Goal · [`ToString`](selection{suffix}) | [test](../tests/Orders/Check.cs) |\n"
                for n in ("01", "02")), encoding="utf-8")
        (self.cases / "Samples.cs").write_text("Case01.Example.Run, Case02.Example.Run", encoding="utf-8")
        for n in ("01", "02"):
            (self.cases / f"Case{n}.cs").write_text(
                f"// Input: Price | 単価\n// Try: Read | 読む\nnamespace Scenarios.Case{n};\n"
                "public static class Example { public static string Run(int input) => input.ToString(); }",
                encoding="utf-8")

    def test_source_and_translated_prompt(self):
        en = entries(self.root, "revision", False)[1]
        ja = entries(self.root, "revision", True)[1]
        self.assertEqual((en["Input"], ja["Input"], ja["Hint"]), ("Price", "単価", "読む"))
        self.assertEqual(en["Code"], ja["Code"])
        self.assertTrue(ja["Source"].endswith("revision/site/Scenarios/Case02.cs"))
        self.assertTrue(en["Test"].endswith("revision/tests/Orders/Check.cs"))
        self.assertEqual(ja["Guide"], "ja/docs/selection/")

    def test_mismatched_task_or_unrelated_api(self):
        for suffix in (".md", ".ja.md"):
            guide = self.root / ("docs/use-cases" + suffix)
            guide.write_text(guide.read_text(encoding="utf-8").replace("ToString", "Unrelated"), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "Match the English" if suffix == ".md" else "Unrelated"):
                entries(self.root, "rev", False)

    def test_missing_translation_or_source(self):
        case = self.cases / "Case02.cs"
        case.write_text(case.read_text(encoding="utf-8").replace(" | 単価", ""), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Japanese Input"):
            entries(self.root, "revision", False)
        case.unlink()
        with self.assertRaisesRegex(ValueError, "numeric order"):
            entries(self.root, "revision", True)

    def test_order_and_index(self):
        (self.cases / "Samples.cs").write_text("Case02.Example.Run, Case01.Example.Run", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "numeric order"):
            entries(self.root, "revision", False)
        with self.assertRaisesRegex(ValueError, "Unknown example"):
            link_examples({"html": "<tr><td>定義</td><td>01・03</td><td><code>A</code></td></tr>"}, "docs/public-types/", "../", True, 2)
        with self.assertRaisesRegex(ValueError, "every example"):
            link_examples({"html": "<td>01</td>"}, "docs/use-cases/", "../", False, 2)

    def test_invalid_case_rows(self):
        guide = self.root / "docs/use-cases.ja.md"
        rows = guide.read_text(encoding="utf-8")
        for bad in (rows + "| bad | Title | Goal | [test](../tests/Orders/Check.cs) |\n",
                    rows.replace("Goal", " "), rows.replace("[test]", "[ ]"),
                    rows.replace("../tests/Orders/Check.cs", "../docs/use-cases.md")):
            guide.write_text(bad, encoding="utf-8")
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                entries(self.root, "rev", False)

    def test_invalid_test_source_in_both_languages(self):
        for suffix in (".md", ".ja.md"):
            page = self.root / ("docs/use-cases" + suffix)
            text = page.read_text(encoding="utf-8")
            page.write_text(text.replace("../tests/Orders/Check.cs", "../docs/use-cases.md"), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "verification source"):
            entries(self.root, "rev", True)

    def test_case_links_preserve_the_test(self):
        rows = [f'<tr><td>{n}</td><td>Title</td><td>Goal</td><td><a href="test.cs">Test</a></td></tr>'
                for n in ("01", "02")]
        article = {"html": "".join(rows)}
        link_examples(article, "docs/use-cases/", "../", False, 2)
        self.assertEqual(article["html"].count('href="test.cs"'), 2)
        self.assertEqual(article["html"].count('href="../playground/?case='), 2)
        for bad in (rows[0] * 2, "".join(rows).replace(">Test<", "><"), "".join(rows).replace(">Goal<", "><")):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                link_examples({"html": bad}, "docs/use-cases/", "../", False, 2)

    def test_invalid_type_references(self):
        for refs in ("00", "1", "01, 01", "01, x", "01・02", "02, "):
            article = {"html": f"<tr><td>Definition</td><td>{refs}</td><td><code>A</code></td></tr>"}
            with self.subTest(refs=refs), self.assertRaises(ValueError):
                link_examples(article, "docs/public-types/", "../", False, 2)


class WorkflowTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        folder = self.root / "examples/Workflows"
        folder.mkdir(parents=True)
        self.program = folder / "Program.cs"
        self.program.write_text('var examples = new Dictionary<string, Func<int, string>>\n'
                                '{\n    ["pricing"] = Pricing.Run,\n    ["audit"] = Audit.Run\n};\n', encoding="utf-8")
        self.results = {key: [f"{key} {i}" for i in range(1, 100)] for key in ("pricing", "audit")}
        self.source = folder / "Pricing.cs"
        for key in self.results:
            prompts = "// Input: Quantity | 数量\n// Try: Compare | 比較する\n" if key == "audit" else ""
            (folder / f"{key.title()}.cs").write_text(
                prompts + f"namespace Workflows;\ninternal static class {key.title()}\n{{\n"
                '    public static string Run(int input) => "<value>" + input;\n}\n', encoding="utf-8")
        (self.root / "docs").mkdir()
        self.guide = self.root / "docs/workflows.md"
        self.translation = self.root / "docs/workflows.ja.md"
        for guide, action, hint in ((self.guide, "Try 5.", "Read [tax](tax.md)."),
                                    (self.translation, "5 を試す", "[税額](tax.ja.md)を読む。")):
            suffix = ".ja.md" if guide == self.translation else ".md"
            guide.write_text("| Name | Input | Explanation |\n|---|---|---|\n" + "".join(
                f"| [{key}](../examples/Workflows/{key.title()}.cs) | {action} | {hint} · [`Run`](keys{suffix}) |\n"
                for key in ("audit", "pricing")), encoding="utf-8")
        self.enterContext(patch.dict("catalog.LABELS", {
            "pricing": (("Price a plan", "Extras"), ("プランの料金", "追加数")),
            "audit": (("Check a move", "Units"), ("移動の確認", "個数"))}, clear=True))

    def items(self, ja=False):
        return workflows(self.root, "abc", ja, self.results)

    def test_matches_by_key_and_shows_whole_source(self):
        items = self.items()
        ja = self.items(True)
        self.assertEqual([item["Key"] for item in items], ["audit", "pricing"])
        self.assertEqual((items[0]["Input"], ja[0]["Hint"]), ("Quantity", "比較する"))
        self.assertNotIn("Try:", items[0]["Code"])
        self.assertEqual((items[1]["Input"], ja[1]["Title"]), ("Extras", "プランの料金"))
        self.assertEqual(items[1]["Hint"], "Try 5. Read tax.")
        self.assertEqual(ja[1]["Hint"], "5 を試す。税額を読む。")
        self.assertEqual(items[1]["Code"], ja[1]["Code"])
        self.assertIn("&lt;value&gt;", items[1]["Code"])
        self.assertTrue(items[1]["Source"].endswith("/abc/examples/Workflows/Pricing.cs"))
        self.assertIn("Pricing", items[1]["Search"])
        self.assertEqual(items[1]["Results"][-1], "pricing 99")

    def test_reject_wrong_or_missing_registration(self):
        for path, old, wrong in [
            (self.program, "Pricing.Run", "Audit.Run"),
            (self.program, '["pricing"]', '["audit"]'),
            (self.program, '["pricing"] = Pricing.Run,', ''),
            (self.program, '["pricing"] = Pricing.Run,', '["pricing"] = Pricing.Run, ["pricing"] = Pricing.Run,'),
            (self.guide, "Pricing.cs", "Audit.cs"),
            (self.translation, "[pricing]", "[audit]"),
            (self.translation, "5 を試す", " "),
            (self.guide, "Read [tax](tax.md).", " "),
            (self.guide, "Try 5.", "Try | 5."),
            (self.source, "class Pricing", "class Other"),
            (self.source, "Run(int input)", "Run(string input)"),
            (self.source, "namespace Workflows;", "// Input: English only\nnamespace Workflows;")]:
            text = path.read_text(encoding="utf-8")
            self.assertIn(old, text)
            path.write_text(text.replace(old, wrong), encoding="utf-8")
            with self.subTest(wrong=wrong), self.assertRaises(ValueError):
                self.items()
            path.write_text(text, encoding="utf-8")
        extra = self.source.with_name("Extra.cs")
        extra.touch()
        with self.assertRaises(ValueError):
            self.items()
        extra.unlink()
        self.source.unlink()
        with self.assertRaises(ValueError):
            self.items()

    def test_both_guides_must_cover_each_workflow_once(self):
        pages = [self.guide, self.translation]
        original = [p.read_text(encoding="utf-8").splitlines(keepends=True) for p in pages]
        for index in (0, 1):
            for page, lines in zip(pages, original):
                page.write_text("".join(lines[:-1] if index == 0 else lines + lines[-1:]), encoding="utf-8")
            with self.subTest(index=index), self.assertRaises(ValueError):
                self.items()

    def test_both_languages_need_labels(self):
        with patch.dict("catalog.LABELS", {"pricing": (("Title", "Input"), ("題名", ""))}):
            with self.assertRaisesRegex(ValueError, "labels"):
                self.items()

    def test_results_cover_each_input(self):
        values = self.results["audit"]
        for bad in (values[:-1], values + ["extra"], [""] * 99, [None] * 99, "x" * 99):
            self.results["audit"] = bad
            with self.subTest(bad=type(bad)), self.assertRaises(ValueError):
                self.items()
        del self.results["audit"]
        with self.assertRaises(ValueError):
            self.items()
        self.results.update(audit=values, extra=values)
        with self.assertRaises(ValueError):
            self.items()

    def test_link_each_source_once(self):
        items = self.items()
        rows = [f'<tr><td><a href="{item["Source"]}">{item["Key"]}</a></td><td>Try</td><td>Hint</td></tr>'
                for item in items]
        article = {"html": "".join(rows)}
        link_workflows(article, "../../ja/", True, items)
        for item in items:
            self.assertEqual(article["html"].count(item["Source"]), 1)
            self.assertEqual(article["html"].count(f'../../ja/playground/?workflow={item["Key"]}'), 1)
        self.assertEqual(article["html"].count('class="try-it"'), 2)
        for bad in (rows[0], rows[0] * 2, "".join(rows).replace("abc/", "old/"),
                    "".join(rows).replace(">pricing<", ">audit<"), "".join(rows).replace(">Try<", "><")):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                link_workflows({"html": bad}, "../../", False, items)

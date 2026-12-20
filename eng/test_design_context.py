from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import dev
from design_context import changed_paths, check_design, context


class DesignTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        for folder in ("docs", "src", "tests"):
            (self.root / folder).mkdir()
        (self.root / "src/X.cs").write_text("class SelectionIndex {}", encoding="utf-8")
        self.test = self.root / "tests/Order.cs"
        self.test.touch()
        self.link = "[`SelectionIndex`](../src/X.cs) [check](../tests/Order.cs)"
        self.en = self.root / "docs/design.md"
        self.ja = self.root / "docs/design.ja.md"
        self.en.write_text(self.link, encoding="utf-8")
        self.ja.write_text("欠損した注文 " + self.link, encoding="utf-8")

    def test_suggestions_keep_performance_local_and_include_cross_cutting_concepts(self):
        from product_review import review
        lines = (Path(__file__).resolve().parents[1] / "docs/design.ja.md").read_text(encoding="utf-8").splitlines()
        for query, expected in [
            ("検証メッセージを多言語対応する属性", ["L1", "L3", "V02", "V05", "StructureDisplayResource"]),
            ("提供価値を再定義", ["L0", "README"]),
            ("編集 API の簡素化", ["V02", "L3", "Playground"]),
        ]:
            hint = review(query, [], lines)
            for item in expected:
                self.assertIn(item, hint)
        hint = review("比較処理の高速化", [], lines)
        self.assertIn("L4 L5", hint)
        self.assertNotIn("L0", hint)
        self.assertEqual("", review("xyzzy", [], lines))
        self.assertIn("L5", review("", ["tests/Review.cs"], lines))

    def test_check_existing_file_after_rename(self):
        check_design(self.root, {})
        (self.root / "src/X.cs").write_text("class SelectionIndex2 {}", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "SelectionIndex"):
            check_design(self.root, {})

    def test_test_link_must_stay_with_implementation(self):
        self.ja.write_text(self.link.replace(" [check]", "\n[check]"), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "同じ行"):
            check_design(self.root, {})

    def test_detect_different_associations_with_identical_file_sets(self):
        lines = [self.link, self.link.replace("Order.cs", "Other.cs").replace("SelectionIndex", "Other")]
        (self.root / "src/X.cs").write_text("class SelectionIndex {} class Other {}", encoding="utf-8")
        (self.root / "tests/Other.cs").touch()
        self.en.write_text("\n".join(lines), encoding="utf-8")
        self.ja.write_text("\n".join(lines).replace("Order.cs", "Tmp.cs")
                           .replace("Other.cs", "Order.cs").replace("Tmp.cs", "Other.cs"), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "日英"):
            check_design(self.root, {})

    def test_case_links_follow_registry(self):
        self.ja.write_text(self.link + " [例](../site/Scenarios/Case02.cs)", encoding="utf-8")
        check_design(self.root, {2: self.test})
        with self.assertRaisesRegex(ValueError, "Case02"):
            check_design(self.root, {2: self.root / "tests/Other.cs"})

    def test_context_is_bounded_and_tracks_edits(self):
        self.assertIn("design.ja.md#L1", context(self.root, "欠損", []))
        self.ja.write_text("\n最新 " + self.link + "\n" + "最新" * 2000, encoding="utf-8")
        text = context(self.root, "最新", [])
        self.assertEqual(text, context(self.root, "", ["tests/Order.cs"]))
        self.assertIn("#L2", text)
        self.assertLessEqual(len(text), 1800)
        self.assertEqual(context(self.root, "欠損", []), "")

    def test_token_cap_includes_source_and_newline_without_splitting(self):
        fake = SimpleNamespace(get_encoding=lambda name: SimpleNamespace(encode=lambda s, **kwargs: list(s)))
        with patch.dict("sys.modules", tiktoken=fake):
            text = context(self.root, "SelectionIndex", [])
            self.assertTrue(text)
            self.assertEqual(context(self.root, "SelectionIndex", [], budget=len(text)), text)
            self.assertEqual(context(self.root, "SelectionIndex", [], budget=len(text)-1), "")

    def test_opt_in_bindings_preserve_distinct_sites(self):
        with self.assertRaisesRegex(ValueError, "members.json"):
            context(self.root, "HiddenChangeCount", [], roslyn=True)
        folder = self.root / "artifacts/playground-api"
        folder.mkdir(parents=True)
        data = {"P:Foo.HiddenChangeCount": {"Signature": "Foo.HiddenChangeCount",
                "Uses": [{"File": "site/Scenarios/Case49.cs", "Line": n} for n in (17, 21)]}}
        (folder / "members.json").write_text(json.dumps(data), encoding="utf-8")
        self.assertEqual(context(self.root, "HiddenChangeCount", []), "")
        text = context(self.root, "HiddenChangeCount", [], roslyn=True)
        for n in (17, 21):
            self.assertIn(f"Case49.cs#L{n}", text)

    def test_git_paths_include_tracked_changes_only(self):
        def git(*args):
            subprocess.run(["git", *args], cwd=self.root, check=True, capture_output=True)
        git("init", "-q")
        git("add", "src")
        # write-tree and commit-tree avoid user hooks and leave the checkout untouched.
        tree = subprocess.check_output(["git", "write-tree"], cwd=self.root, text=True).strip()
        commit = subprocess.check_output(["git", "-c", "user.name=Test", "-c", "user.email=test@example.org",
                                           "commit-tree", tree, "-m", "base"], cwd=self.root, text=True).strip()
        (self.root / "src/X.cs").unlink()
        self.assertEqual(changed_paths(self.root, commit), ["src/X.cs"])

    def test_cli(self):
        out = StringIO()
        with redirect_stdout(out):
            dev.main(["context", "--change", "送料 非表示", "--path", "site/Scenarios/Case49.cs"])
        for term in ("HiddenChangeCount", "tests/DisplayContracts/GuideChoices.cs", "docs/use-cases.ja.md"):
            self.assertIn(term, out.getvalue())
        for flags in ([], ["--change", "nonexistentxyz"], ["--change", "test", "--budget", "0"]):
            with self.subTest(flags=flags), redirect_stderr(StringIO()), self.assertRaises(SystemExit) as error:
                dev.main(["context", *flags])
            self.assertEqual(error.exception.code, 1)

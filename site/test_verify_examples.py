from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase

from api_index import _source
from verify_examples import (CULTURES, PROJECTS, checkpoints, coverage, published, read, results,
                             verify_api, verify_results, write)


class PlaygroundGate(TestCase):
    file = "site/Scenarios/Case01.cs"
    pages = {file: "01"}
    hits = {file: {10: 2, 20: 0, 21: 1}}

    def api(self, kind="call", file=None, line=10):
        return {"M:Cart.Add(int)": {"Signature": "Cart.Add(int)", "Uses": [
            {"File": file or self.file, "Kind": kind, "Line": line, "Start": line, "End": line}]}}

    def test_source_links_accept_checked_in_razor_without_counting_it_as_a_playground_scenario(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            path = "site/Playground/View.razor"
            (root / path).parent.mkdir(parents=True)
            (root / path).touch()
            (root / path).with_suffix(".js").touch()
            self.assertIn(f"/blob/abc/{path}#L2", _source(root, "abc", path + ":2", "Playground"))
            for target in ("site/Playground/Missing.razor", "site/../" + path, "site/Playground/View.js"):
                with self.subTest(target=target), self.assertRaises(ValueError):
                    _source(root, "abc", target + ":2", "Playground")
            with self.assertRaises(ValueError):
                published([{"Source": f"/blob/abc/{path}"}], [], "abc", {"01": 1})

    def test_only_registered_source_with_hits_can_contribute(self):
        for file in ("tests/App/Example.cs", "examples/Workflows/Program.cs", "site/Scenarios/Case02.cs"):
            with self.subTest(file=file), self.assertRaisesRegex(ValueError, "Cart.Add"):
                verify_api(self.api(file=file), {**self.hits, file: {10: 1}}, self.pages)
        with self.assertRaisesRegex(ValueError, "execution evidence"):
            verify_api(self.api(kind="constant"), {self.file: {1: 0}}, self.pages)

    def test_unused_overload_and_unexecuted_calls_fail(self):
        missing = {"M:Cart.Add(string)": {"Signature": "Cart.Add(string)", "Uses": []}}
        with self.assertRaisesRegex(ValueError, "Cart.Add.*string"):
            verify_api({**self.api(), **missing}, self.hits, self.pages)
        for kind in ("call", "callback", "constant", "unknown"):
            members = self.api(kind, line=20)
            if kind != "callback":
                members["M:Cart.Add(int)"]["Uses"][0]["End"] = 21
            with self.subTest(kind=kind), self.assertRaisesRegex(ValueError, "Cart.Add"):
                verify_api(members, self.hits, self.pages)

    def test_compiler_evidence_and_multiline_calls_link_to_original_source(self):
        for kind in ("type", "constant", "attribute", "call", "callback"):
            members = self.api(kind, line=19)
            if kind in {"call", "callback", "constant"}:
                members["M:Cart.Add(int)"]["Uses"][0]["End"] = 21
            index = verify_api(members, self.hits, self.pages)
            self.assertEqual(index["M:Cart.Add(int)"][1], {"01": (self.file, 19)})

    def test_published_examples_match_exact_revision_and_executed_keys(self):
        examples = [{"Source": "repo/blob/sha/" + self.file}]
        tasks = [{"Key": "stock", "Source": "repo/blob/sha/examples/Workflows/StockCheck.cs"}]
        self.assertEqual(published(examples, tasks, "sha", ["01", "stock"])[self.file], "01")
        for revision, keys in (("stale", ["01", "stock"]), ("sha", ["01"]), ("sha", ["02", "stock"])):
            with self.assertRaisesRegex(ValueError, "published"):
                published(examples, tasks, revision, keys)

    def test_reject_duplicate_or_missing_answers_and_cross_runtime_drift(self):
        with TemporaryDirectory() as directory:
            report = Path(directory)
            path = report / "workflows-net11.0.json"
            for (name, _, _), key in zip(PROJECTS, ("01", "stock"), strict=True):
                for runtime in (10, 11):
                    write(report / f"{name.lower()}-net{runtime}.0.json",
                          {lang: {key: [f"{key} / {n}" for n in range(1, 100)]} for lang in CULTURES})
            original = results(report)
            expected = checkpoints(original)
            verify_results(original, expected)
            changed = results(report)
            changed["ja-JP"]["stock"][98] = "changed on both runtimes"
            with self.assertRaisesRegex(ValueError, "sha256"):
                verify_results(changed, expected)
            expected["ja-JP"]["stock"]["33"] += " "
            with self.assertRaisesRegex(ValueError, "changed result"):
                verify_results(original, expected)
            data = read(path)
            data["ja-JP"]["stock"][98] = "off by one"
            write(path, data)
            with self.assertRaisesRegex(ValueError, "Different .NET"):
                results(report)
            del data["ja-JP"]["stock"]
            write(path, data)
            with self.assertRaisesRegex(ValueError, "both languages"):
                results(report)
            path.write_text('{"stock": 1, "stock": 2}', encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "Duplicate JSON key"):
                read(path)

    def test_coverage_combines_sequence_points_without_crossing_files(self):
        with TemporaryDirectory() as directory:
            report = Path(directory)
            for name, _, _ in PROJECTS:
                key = self.file if name == "Scenarios" else "examples/Workflows/Stock.cs"
                write(report / f"{name}.coverage.json", {name + ".dll": {"/_/" + key: {"Example": {
                    "Run": {"Lines": {"10": 0}}, "Lambda": {"Lines": {"10": 1}}}}}})
            self.assertEqual(coverage(report)[self.file], {10: 1})

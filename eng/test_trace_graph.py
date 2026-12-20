from pathlib import Path
from tempfile import TemporaryDirectory
import json
import unittest

from trace_graph import CASES, DESIGN, GOALS, SCOPE, build, references, render


class TraceTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.design = f"""{GOALS}
|---|---|---|---|
| **Review** | Cost | Check | 01, 02 |
| **Audit** | History | Check | 02 |

{SCOPE}
|---|---|---|
| Input | Read | Edit |

## Shared
[例 01](../site/Scenarios/Case01.cs) [例 02](../site/Scenarios/Case02.cs)
"""
        self.rows = ""
        for n in ("01", "02"):
            self.rows += f"| {n} | Check {n} | Verify · [`Read`](read.md) | [Test](../tests/A/Test.cs) |\n"
            self.write(f"site/Scenarios/Case{n}.cs", "// Input: value\nschema.Read(input);")
        self.write(DESIGN, self.design)
        self.write(CASES, self.rows)
        self.write("src/StructuralView/A.cs", "public int Read(int value) => value;")
        self.write("site/Scenarios/Samples.cs", "Case01.Example.Run, Case02.Example.Run")
        self.write("site/expected.json", '{"ja-JP":{"01":{"7":"a"},"02":{"7":"b"}}}')
        self.write("tests/A/Test.cs", "UseCase.Verified(1);\nUseCase.Verified(2);")

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def graph(self):
        return build(self.root, "rev")

    def test_separate_feature_assemblies_supply_public_declaration_hints(self):
        self.write("src/StructuralView/A.cs", "internal int Read(int value) => value;")
        for package in ("StructuralView.Editing", "StructuralView.Validation"):
            self.write(f"src/{package}/Api.cs", "public static int Read(int value) => value;")
        result = self.graph()
        self.assertEqual([], result["issues"])
        self.assertEqual(2, sum(e["source"] == "api:Read" and e["evidence"] == "name"
                                for e in result["edges"]))

    def test_product_scope_and_retired_concept(self):
        from product_review import HEADER, values
        intro = HEADER + "\n|---|---|---|---|\n| V01 Protect | Draft | [Original](../tests/A/Test.cs) | Review |\n\n"
        self.write(DESIGN, intro + self.design)
        edges = self.graph()["edges"]
        self.assertIn(("value:V01", "concept:Draft"), [(e["source"], e["target"]) for e in edges])
        self.assertTrue(any(e["source"] == "concept:Draft" and e["target"].startswith("goal:") for e in edges))
        self.assertTrue(any(e["source"] == "concept:Draft" and e["target"] == "test:tests/A/Test.cs" for e in edges))
        self.assertIn(("価値の検証", "V01", "tests/A/Test.cs"), references(intro.splitlines(), []))
        self.assertIn(("基本概念", "Draft", "Review"), references(intro.splitlines(), []))
        with self.assertRaisesRegex(ValueError, "未登録"):
            self.write(DESIGN, intro.replace("Review", "Unknown") + self.design)
            self.graph()
        with self.assertRaisesRegex(ValueError, "ID"):
            list(values((intro.rstrip() + "\n| V01 Another | Other | Rule | Review |").splitlines()))

    def test_many_to_many_and_reverse_lookup(self):
        result = self.graph()
        self.assertEqual([], result["issues"])
        edges = result["edges"]
        self.assertEqual(2, sum(e["target"] == "case:02" for e in edges))
        self.assertEqual(2, sum(e["target"] == "test:tests/A/Test.cs" for e in edges))
        self.assertEqual(1, sum(n["kind"] == "design" for n in result["nodes"].values()))
        self.assertEqual(["api:Read"], [e["source"] for e in edges if e["evidence"] == "name"])

    def test_shifted_paragraphs_and_removed_goal(self):
        old = references(self.design.splitlines(), self.rows.splitlines())
        changed = "\n\n" + self.design.replace("01, 02", "02")
        self.write(DESIGN, changed)
        self.assertEqual({("目的", "Review", "01")}, old - references(changed.splitlines(), self.rows.splitlines()))
        self.assertEqual(["case:01"], [key for key, _ in self.graph()["issues"]])

    def test_broken_links_are_reported_without_removing_shared_code(self):
        self.write(DESIGN, self.design.replace("Case02.cs", "Case03.cs"))
        self.write("tests/A/Test.cs", "UseCase.Verified(1);")
        issues = str(self.graph()["issues"])
        for text in ("一覧にない例 03", "設計からの参照なし", "検証の登録"):
            self.assertIn(text, issues)
        self.assertEqual("UseCase.Verified(1);", (self.root / "tests/A/Test.cs").read_text())

    def test_duplicate_number_is_not_silently_merged(self):
        self.write(DESIGN, self.design.replace("01, 02", "01, 01"))
        with self.assertRaisesRegex(ValueError, "重複"):
            self.graph()

    def test_document_text_cannot_close_embedded_data(self):
        self.write(CASES, self.rows.replace("Check 01", "</script><script>bad()"))
        graph = self.graph()
        render(graph, self.root)
        self.assertEqual(graph, json.loads((self.root / "graph.json").read_text(encoding="utf-8")))
        page = (self.root / "index.html").read_text(encoding="utf-8")
        self.assertNotIn("</script><script>bad()", page)
        self.assertIn(r"\u003c/script>", page)

    def test_roslyn_preserves_overloads_shared_workflow_and_test_only_members(self):
        from trace_roslyn import integrate

        path = "site/Scenarios/Case01.cs"
        first = {"File": path, "Line": 2, "Kind": "call"}
        second = dict(first, Line=4)
        shared = dict(first, File="examples/Workflows/Review.cs")
        location = {"File": "src/StructuralView/A.cs", "Line": 1}
        data = dict(sdk="test", key="a", declarations={"M:A.Read(int)": location}, members={
            "M:A.Read(int)": dict(Signature="A.Read(int)", Uses=[first, second, shared]),
            "M:A.Read(string)": dict(Signature="A.Read(string)", Uses=[shared])},
            features=[dict(Id="Validation:M:V.Validate()", Signature="V.Validate()", Site=first)],
            models=[], review={"M:A.Helper": dict(Signature="A.Helper()", Declaration=location,
                                                  Tests=[dict(File="tests/A/Test.cs", Line=3)]),
                               "M:A.Other": dict(Signature="A.Other()", Declaration=location, Tests=[])})
        graph = self.graph()
        integrate(graph, data)
        uses = [e for e in graph["edges"] if e["evidence"] == "roslyn"]
        self.assertTrue(any(e["source"] == "example:01" and e["target"] == "feature:Validation:M:V.Validate()" for e in uses))
        self.assertEqual(["internal:M:A.Other", "case:02"], [k for k, _ in graph["issues"]])
        self.assertEqual([("member:M:A.Read(int)", [2, 4])],
                         [(e["target"], e["lines"]) for e in uses if e["guided"]])
        self.assertEqual(2, sum(e["target"] == "member:M:A.Read(int)" for e in uses))
        self.assertEqual(["test:tests/A/Test.cs"], [e["source"] for e in uses if e["relation"] == "test"])
        self.assertTrue(all(e["source"] in graph["nodes"] and e["target"] in graph["nodes"] for e in uses))

    def test_contract_hits_are_not_published_examples(self):
        from trace_roslyn import integrate
        graph = self.graph()
        hit = dict(Id="Editing:P:Edit.Problems", Signature="Edit.Problems", Kind="property",
                   Site={"File": "tests/A/Test.cs", "Line": 12})
        integrate(graph, dict(sdk="unit", key="key", declarations={}, members={}, features=[hit],
                              models=[], review={}))
        self.assertEqual(["test:tests/A/Test.cs"], [e["source"] for e in graph["edges"]
                         if e["target"] == "feature:Editing:P:Edit.Problems"])
        self.assertIn("case:01", [key for key, _ in graph["issues"]])

    def test_analysis_cache_tracks_source_and_sdk_but_not_markdown(self):
        from trace_roslyn import fingerprint

        self.write("eng/trace_roslyn.py", "")
        self.write("src/StructuralView/obj/Generated.cs", "")
        before = fingerprint(self.root, "sdk")
        self.write(DESIGN, self.design + "\n")
        self.write("src/StructuralView/obj/Generated.cs", "generated")
        self.assertEqual(before, fingerprint(self.root, "sdk"))
        self.assertNotEqual(before, fingerprint(self.root, "new-sdk"))
        self.write("site/Scenarios/Case01.cs", 'Console.WriteLine("Read");')
        self.assertNotEqual(before, fingerprint(self.root, "sdk"))

    def add(self, *rows):
        from trace_proposal import HEADER, integrate
        graph = self.graph()
        integrate(graph, self.root, "\n".join((HEADER, "|---|---|---|---|---|", *rows)))
        return graph

    def test_proposed_relationships_are_distinct(self):
        graph = self.add("| E01 | Pick | Check | 01, 02 | tests/A/Test.cs |",
                         "| E02 | Save | Check | なし | 未登録 |",
                         "| E03 | Copy | Check | 01 | tests/other.cs |")
        self.assertEqual(["proposal:E02", "proposal:E03"], [key for key, _ in graph["issues"]])
        self.assertEqual(["case:01", "case:02", "test:tests/A/Test.cs"],
                         [e["target"] for e in graph["edges"] if e["source"] == "proposal:E01"])
        self.assertEqual(2, sum(v["kind"] == "goal" for v in graph["nodes"].values()))

    def test_invalid_proposals(self):
        row = "| E01 | Pick | Check | 01 | tests/A/Test.cs |"
        for rows in [(), (row, row), (row.replace(" 01 ", " 99 "),),
                     (row.replace("tests/", "../"),), ("| E02 |",)]:
            with self.subTest(rows=rows), self.assertRaises(ValueError):
                self.add(*rows)

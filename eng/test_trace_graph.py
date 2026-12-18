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

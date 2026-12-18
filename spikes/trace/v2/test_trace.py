import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import trace_v2 as t
from replay import score
from syntax import changed


class TraceTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.raw = t.MODEL.read_text(encoding="utf8")
        cls.data = t.graph(cls.raw)
        cls.catalog = t.evidence(t.ROOT)
        cls.apis = {a for row in cls.data.values() for a in row.get("api",[])}
        cls.decl = t.declarations(t.ROOT,cls.apis)
        cls.links = t.bind(cls.data,cls.catalog,cls.decl)

    def test_graph_errors(self):
        for old,new in [("version: 1","version: 1\nversion: 1"),
                        ("origin: inferred","origin: confirmed"),
                        ("[G-REVIEW]","[G-IDENTITY]"),
                        ("[R-HIDE]","[U-HIDE]"),
                        ("[U-HIDE]","[U-NONE]"),
                        ("[U-HIDE]","[U-REORDER]")]:
            with self.subTest(new=new),self.assertRaises(ValueError):
                t.graph(self.raw.replace(old,new,1))

    def test_registration(self):
        self.assertEqual([39],[n for n,r in self.catalog.items() if not r["registration"]])
        self.assertEqual([17,48],self.links["StructureRepeat.ByKey"]["A-KEY"])
        self.assertEqual({17,48},t.cases_for(self.data,"G-IDENTITY"))
        self.assertEqual({17,48,49},t.cases_for(self.data,"G-REVIEW"))
        self.assertEqual([49],self.links["StructureComparison.ForDisplay"]["A-HIDE"])

    def test_context(self):
        ctx = t.context(self.data,self.catalog,self.decl,self.links,{49})
        self.assertIn("D-DISPLAY",ctx["intent"])
        self.assertNotIn("A-KEY",ctx["intent"])
        self.assertEqual({49},set(ctx["evidence"]))

    def test_invalid_evidence(self):
        original = t.read
        for path,old,new in [
            ("tests/DisplayContracts/GuideChoices.cs","UseCase.Verified(49);","// UseCase.Verified(49);"),
            ("docs/use-cases.ja.md","GuideChoices.cs","Wrong.cs"),
            ("site/Scenarios/Samples.cs","Case17.Example.Run","Case18.Example.Run"),
            ("site/Scenarios/Case49.cs","Scenarios.Case49","Scenarios.Case48"),
            ("eng/verify_usage.py","def verify_usage(","def old_usage(")]:
            def replace(root,p):
                text = original(root,p)
                return text.replace(old,new) if p==path else text
            with self.subTest(path=path),patch.object(t,"read",replace),self.assertRaises(ValueError):
                t.evidence(t.ROOT)

    def test_missing_api(self):
        with self.assertRaises(ValueError):
            t.bind(self.data,self.catalog,{**self.decl,"StructureRepeat.ByKey":[]})
        with self.assertRaises(ValueError):
            t.bind(self.data,{**self.catalog,49:{"members":[]}},self.decl)

    def test_rename_and_overloads(self):
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)/"src/StructuralView"
            folder.mkdir(parents=True)
            p = folder/"renamed.cs"
            p.write_text("public class C { public void F(){} public void F(int i){} private void F(bool b){} }")
            self.assertEqual(2,len(t.declarations(Path(d),{"C.F"})["C.F"]))

    def test_semantic_change(self):
        inverted = t.graph(self.raw.replace("総数に含める","総数から除く"))
        self.assertEqual({"R-HIDE":{"before":[49],"after":[49]}},t.delta(self.data,inverted))
        swapped = t.graph(self.raw.replace("[17]","[99]").replace("[48]","[17]").replace("[99]","[48]"))
        self.assertEqual([48],t.delta(self.data,swapped)["A-REQUEST"]["after"])
        with self.assertRaises(ValueError):
            t.bind(swapped,self.catalog,self.decl)

    def test_multi_change(self):
        a = "class C {\n void F(){ A(); }\n void Stable(){}\n void G(){ B(); }\n}"
        diff = changed(a,a.replace("A();","D();").replace("B();","E();"))
        self.assertTrue({"A","B","D","E","F","G"} <= diff)
        self.assertNotIn("Stable",diff)

    def test_scores(self):
        def load(file):
            return json.loads((t.HERE/file).read_text())
        self.assertEqual(load("scores.json"),score(load("predictions.json"),load("labels.json")))


if __name__=="__main__":
    unittest.main()

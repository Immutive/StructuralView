"""Reproducible paired experiments. The oracle is limited to three scenarios."""
import json
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from difflib import ndiff
from trace import HERE, ROOT, ANCHORS, check, load, impact, compare

# Each snippet must be present on the base branch. The expected cases are
# explicit judgments, not computed from graph traversal.
tests = "tests/DisplayContracts/GuideChoices.cs"
keys = "docs/keys.ja.md"
trials = [
    (tests, "ForDisplay · 2 changes", [49]),
    (tests, "ByIndex(0) · ID 7", [48]),
    (tests, "Only the second comparison", [49]),
    (keys, "明細 10、7、9", [17]),
    (keys, "7 → 7", [48]),
    ("src/StructuralView/StructureDisplayComparison.cs", "HiddenChangeCount = summary.Hidden", [49]),
    ("src/StructuralView/Definitions.Selection.cs", "return Bind(E.ElementSelector.ByKey", [17,48,49]),
    ("site/Scenarios/Case17.cs", "int[] ids", [17]),
    ("site/Scenarios/Case49.cs", "price, fields.Shipping", [49]),
    (tests, "UseCase.Verified(48)", [48]),
]


def score(model, precise):
    tp = fp = fn = fallback = 0
    for path, token, expected in trials:
        line, = [s for s in (ROOT / path).read_text(encoding="utf8").splitlines() if token in s]
        result = impact(model, {path:line}, precise)
        found = {int(k[2:]) for k in result["cases"]}
        target = set(expected)
        tp += len(found & target)
        fp += len(found - target)
        fn += len(target - found)
        fallback += bool(result["review"])
    return dict(tp=tp,fp=fp,fn=fn,fallback=fallback)


def measure(run, repeat):
    run()
    times = []
    for _ in range(repeat):
        start = time.perf_counter()
        run()
        times.append(round((time.perf_counter()-start)*1000,2))
    return dict(median_ms=statistics.median(times), samples_ms=times)


def evaluate(ext, folder):
    original = HERE / ("model." + ext)
    raw = original.read_text(encoding="utf8")
    model = check(load(original))
    tmp = folder / original.name
    # Apply a clarification, add an independent requirement, then retire it.
    clarified = raw.replace("比較結果の総数", "非表示分を含む変更総数")
    if ext == "yaml":
        extra = "- id: R-50\n  text: 非表示件数を確認できる\n  parents: [U-49]\n"
        added = clarified.replace("[R-49]", "[R-49, R-50]") + extra
    else:
        extra = "\n[REQUIREMENT]\nUID: R-50\nSTATEMENT: 非表示件数を確認できる\nRELATIONS:\n- TYPE: Parent\n  VALUE: U-49\n"
        added = clarified + "- TYPE: Parent\n  VALUE: R-50\n" + extra
    previous = raw
    edits = []
    for current in (clarified, added, clarified):
        tmp.write_text(current, encoding="utf8")
        updated = check(load(tmp))
        assert ("R-50" in updated) == (current == added)
        assert "非表示分" in updated["R-49"][0]
        edits.append(sum(s[:2] in ("+ ","- ") for s in ndiff(previous.splitlines(),current.splitlines())))
        previous = current
    wrong_kind = raw.replace("parents: [G-1]", "parents: [R-17]", 1) if ext == "yaml" else raw.replace("VALUE: G-1","VALUE: R-17",1)
    for bad in [raw.replace("R-17","R-48"), raw.replace("G-1","G-9",1),
                wrong_kind,
                raw.replace("A-17","A-99"),raw.replace("表示の絞り込みで比較結果の総数を変えない","")]:
        tmp.write_text(bad, encoding="utf8")
        try:
            check(load(tmp))
        except (ValueError,KeyError):
            continue
        raise AssertionError("accepted bad input")
    # An inverted obligation is syntactically valid. The diff must expose it.
    tmp.write_text(raw.replace("変えない", "変える"),encoding="utf8")
    reversed_rule = check(load(tmp))
    assert compare(model,reversed_rule)["after"]["A-49"] == ["U-49"]
    # Same-kind mislink should remain structurally valid. Show actual loss.
    tmp.write_text(raw.replace("A-17","TEMP").replace("A-48","A-17").replace("TEMP","A-48"),encoding="utf8")
    wrong = check(load(tmp))
    delta = compare(model,wrong)
    assert delta["before"]["A-17"] == ["U-17"] and delta["after"]["A-17"] == ["U-48"]
    cold = measure(lambda:subprocess.run([sys.executable,str(HERE/"trace.py"),ext,"--id","A-49"],
                                        check=True,stdout=subprocess.DEVNULL), 11)
    return model, dict(bytes=len(raw.encode()),lines=len(raw.splitlines()),edits=edits,
                       file=score(model,False),line=score(model,True),mislink=score(wrong,True),
                       cli=cold,swap=delta)


def scale(ext, folder, n):
    # Disjoint copies: no extra source anchors, measure parsing plus graph checks.
    import re
    raw = (HERE / ("model."+ext)).read_text(encoding="utf8")
    head, body = (raw.split("\n\n",1) if ext == "sdoc" else ("",raw))
    target = folder / ("scale."+ext)
    units = [re.sub(r"\b[GURA]-[A-Z0-9]+", lambda m:m[0]+"X"+str(i),body) for i in range(n)]
    target.write_text((head+"\n\n" if head else "")+"\n".join(units),encoding="utf8")
    refs = {k+"X"+str(i):v for i in range(n) for k,v in ANCHORS.items()}
    def run():
        assert len(check(load(target),refs)) == n*12
    return measure(run,5)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as d:
        a,x = evaluate("yaml",Path(d))
        b,y = evaluate("sdoc",Path(d))
        assert a == b and x["line"] == y["line"]
        assert x["line"]["fn"] == 0 and x["line"]["fp"] < x["file"]["fp"]
        assert x["mislink"]["fn"] > 0
        assert impact(a,{},seeds=["A-49"]) == impact(b,{},seeds=["A-49"])
        assert impact(a,{"unknown.cs":"x"})["review"]
        for token in ["missing-token-000","ByIndex"]:
            try:
                check(load(HERE/"model.yaml"),{**ANCHORS,"A-48":[(keys,token)]})
            except ValueError:
                continue
            raise AssertionError(token)
        for ext,result in [("yaml",x),("sdoc",y)]:
            result["scale"] = {str(12*n):scale(ext,Path(d),n) for n in (10,100)}
        print(json.dumps(dict(yaml=x,sdoc=y),indent=2))

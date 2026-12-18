"""Replay with a full Git clone or an extracted, read-only pair of snapshots."""
from collections import Counter
from pathlib import Path
from xml.etree import ElementTree
import argparse
import json
import subprocess
from syntax import names, changed

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]


def git(*args):
    return subprocess.check_output(["git",*args], cwd=ROOT).decode("utf-8-sig")


def predict(meta, folder=None):
    def read(side, path):
        if folder:
            f = folder / side / path
            return f.read_text(encoding="utf-8-sig") if f.exists() else ""
        revision = meta[side]
        if not git("ls-tree","--name-only",revision,"--",path).strip():
            return ""
        return git("show",revision+":"+path)

    solution = ElementTree.fromstring(read("base","StructuralView.slnx"))
    projects = sorted({p.attrib["Path"].split("/")[1] for p in solution.iter("Project")
                       if p.attrib["Path"].startswith("tests/")})
    tokens = set()
    absent = []
    for path in meta["src"]:
        a,b = read("base",path),read("head",path)
        if not a and not b:
            raise ValueError(path)
        if not a or not b:
            absent.append(["head" if a else "base",path])
        tokens.update(changed(a,b))
    index = {p:names(read("base",f"tests/{p}/Program.cs")) for p in projects}
    freq = Counter(t for ts in index.values() for t in ts)
    matches = {p:sorted(tokens & ts,key=lambda t:(freq[t],t)) for p,ts in index.items()}
    scores = {p:sum(1/freq[t] for t in ts) for p,ts in matches.items() if ts}
    top = sorted(scores,key=lambda p:(-scores[p],p))[:3]
    return dict(n=meta["n"],projects=projects,missing=[p for p in projects if not index[p]],
                absent=absent,top={p:matches[p][:5] for p in top})


def score(predictions, labels):
    rows = []
    for record in predictions:
        n = record["n"]
        actual = set(labels[str(n)])
        population = set(record["projects"])
        top = set(record["top"])
        rows.append(dict(n=n,total=len(population),hits=sorted(actual & top),
                         missed=sorted((actual & population)-top),extra=sorted(top-actual),
                         new=sorted(actual-population)))
    return rows


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--snapshots",type=Path)
    parser.add_argument("--score",type=Path,help="Previously saved prediction JSON")
    args = parser.parse_args()
    if args.score:
        result = score(json.loads(args.score.read_text()),json.loads((HERE/"labels.json").read_text()))
    else:
        records = json.loads((HERE/"revisions.json").read_text())
        result = [predict(r,args.snapshots / str(r["n"]) if args.snapshots else None) for r in records]
    print(json.dumps(result,indent=2))


if __name__ == "__main__":
    main()

"""Run from any directory with Python 3.12. No writes to the checkout."""
from pathlib import Path
from graphlib import TopologicalSorter
import argparse
import json
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ANCHORS = json.loads((HERE / "anchors.json").read_text(encoding="utf8"))


def load(path):
    if path.suffix == ".yaml":
        import fastjsonschema
        import yaml

        class UniqueLoader(yaml.SafeLoader):
            def construct_mapping(self, node, deep=False):
                result = super().construct_mapping(node, deep)
                if len(result) != len(node.value):
                    raise ValueError("duplicate YAML key")
                return result

        rows = yaml.load(path.read_text(encoding="utf8"), Loader=UniqueLoader)
        fastjsonschema.compile(json.loads((HERE / "schema.json").read_text()))(rows)
        return rows
    with tempfile.TemporaryDirectory() as dest:
        p = subprocess.run(["strictdoc", "export", str(path), "--formats", "json",
                            "--no-parallelization", "--output-dir", dest],
                           capture_output=True, text=True, cwd=HERE)
        if p.returncode:
            raise ValueError((p.stdout + p.stderr)[-900:])
        doc, = json.loads((Path(dest) / "json/index.json").read_text(encoding="utf8"))["DOCUMENTS"]
        rows = []
        for n in doc["NODES"]:
            rel = n.get("RELATIONS", [])
            if any(r["TYPE"] != "Parent" for r in rel):
                raise ValueError("unsupported relation")
            rows.append(dict(id=n["UID"], text=n["STATEMENT"],
                             parents=[r["VALUE"] for r in rel]))
        return rows


def check(rows, anchors=ANCHORS, root=ROOT):
    model = {r["id"]: (r["text"], r.get("parents", [])) for r in rows}
    if not model or len(model) != len(rows):
        raise ValueError("empty or duplicate ID")
    for uid, (text, parents) in model.items():
        kind = uid.split("-")[0]
        if not text.strip() or kind not in ("G", "U", "R", "A"):
            raise ValueError(uid)
        if bool(parents) != (kind != "G") or len(parents) != len(set(parents)):
            raise ValueError("invalid parents " + uid)
        for p in parents:
            if p not in model or p.split("-")[0] != {"U":"G","R":"U","A":"R"}.get(kind):
                raise ValueError(f"{uid} -> {p}")
    TopologicalSorter({k:v[1] for k,v in model.items()}).prepare()
    if {k for k in model if k.startswith("A-")} != set(anchors):
        raise ValueError("architecture mapping")
    covered = {p for _, parents in model.values() for p in parents}
    if set(model) - covered - set(anchors):
        raise ValueError("orphan")
    cache = {}
    for k, refs in anchors.items():
        if not refs:
            raise ValueError(k)
        for path, token in refs:
            if path not in cache:
                cache[path] = (root / path).read_text(encoding="utf8")
            if not token or cache[path].count(token) != 1:
                raise ValueError(f"{k}: missing or ambiguous {path} {token}")
    return model


def impact(model, changes, precise=True, seeds=()):
    # Only walk upward to use cases. Never expand across a shared goal.
    hits, warnings = set(seeds), []
    for path, lines in changes.items():
        refs = [(k,t) for k, entries in ANCHORS.items() for f,t in entries if f == path]
        exact = {k for k,t in refs if t in lines}
        if not refs:
            warnings.append("unmapped " + path)
        elif not exact and precise:
            warnings.append("file fallback " + path)
        hits.update(exact if precise and exact else {k for k,_ in refs})
    if hits - model.keys():
        raise ValueError("unknown seed")
    direct = sorted(hits)
    for kind in ("A", "R", "U"):
        hits.update({p for k in hits if k.startswith(kind+"-") for p in model[k][1]})
    cases = sorted(k for k in hits if k.startswith("U-"))
    # Include supporting requirements for each case without spreading to siblings.
    for kind in ("R", "A"):
        hits.update(k for k,(_,ps) in model.items() if k.startswith(kind+"-") and hits.intersection(ps))
    return dict(direct=direct, cases=cases, review=warnings,
                context={k:model[k][0] for k in sorted(hits)},
                evidence={k:ANCHORS[k] for k in sorted(hits & ANCHORS.keys())})


def compare(before, after):
    changed = sorted(k for k in before.keys() | after.keys() if before.get(k) != after.get(k))
    result = {}
    for name, graph in [("before", before), ("after", after)]:
        affected = set(changed) & graph.keys()
        # For changes to intent, traverse down before resolving the linked cases.
        for kind in ("U","R","A"):
            affected.update(k for k,(_,parents) in graph.items()
                            if k.startswith(kind+"-") and affected.intersection(parents))
        result[name] = {k:impact(graph,{},seeds=[k])["cases"] for k in sorted(affected)}
    return result


def diff(base):
    def git(*args):
        return subprocess.check_output(["git","-c","core.quotePath=false","diff",
                                        "--no-renames",*args,base,"--"],cwd=ROOT,text=True)
    return {p: "\n".join(line[1:] for line in git_for_path(base,p).splitlines()
                          if line.startswith(("+","-")) and not line.startswith(("+++","---")))
            for p in git("--name-only").splitlines()}


def git_for_path(base, path):
    return subprocess.check_output(["git","diff","--no-renames","-U0",base,"--",path],
                                   cwd=ROOT,text=True,errors="replace")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("format", choices=["yaml","sdoc"])
    parser.add_argument("--base")
    parser.add_argument("--id", action="append", default=[])
    parser.add_argument("--view", action="store_true")
    args = parser.parse_args()
    source = HERE / ("model." + args.format)
    m = check(load(source))
    if args.view:
        print("# StructuralView\n")
        for k,(title,parents) in m.items():
            print(f"## {k} {title}\n")
            if parents:
                print("上位 " + ", ".join(parents) + "\n")
            for path,token in ANCHORS.get(k,[]):
                print(f"- [{path}]({path}) — `{token}`")
            print()
    else:
        changes = diff(args.base) if args.base else {}
        rel = source.relative_to(ROOT).as_posix()
        delta = None
        if rel in changes:
            previous = subprocess.run(["git","show",args.base+":"+rel], cwd=ROOT, capture_output=True)
            if previous.returncode == 0:
                with tempfile.TemporaryDirectory() as folder:
                    old = Path(folder) / source.name
                    old.write_bytes(previous.stdout)
                    prior = {r["id"]:(r["text"],r.get("parents",[])) for r in load(old)}
                    delta = compare(prior,m)
                del changes[rel]
        report = impact(m,changes,seeds=args.id) if args.base or args.id else {"checked":len(m)}
        if delta is not None:
            report["model_change"] = delta
        print(json.dumps(report, ensure_ascii=False))

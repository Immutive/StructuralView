"""Query versioned intent and discover evidence in the checkout. Read-only."""
import argparse
import ast
from graphlib import TopologicalSorter
import json
from pathlib import Path
import re
import subprocess
import fastjsonschema
import yaml
from syntax import nodes, parse, changed

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
MODEL = HERE/"knowledge.yaml"
VALIDATE = fastjsonschema.compile(json.loads((HERE/"schema.json").read_text()))
RULES = {"contributes_to":("GU","G"),"derived_from":("R","U"),
         "satisfies":("A","R"),"explains":("D","A")}
LINKS = [*RULES,"part_of","refines"]


class Unique(yaml.SafeLoader):
    def construct_mapping(self,node,deep=False):
        result = super().construct_mapping(node,deep)
        if len(result) != len(node.value):
            raise ValueError("duplicate YAML key")
        return result


def refs(row):
    return {v for rel in LINKS for v in row.get(rel,[])}


def graph(raw):
    data = VALIDATE(yaml.load(raw,Loader=Unique))["nodes"]
    incoming = set()
    for key,row in data.items():
        kind = key[0]
        if row["origin"] == "confirmed" and not row.get("source"):
            raise ValueError("missing decision source "+key)
        if ("cases" in row) != (kind=="U") or ("api" in row) != (kind=="A"):
            raise ValueError("case/API ownership "+key)
        for rel,(sources,target) in RULES.items():
            if (kind in sources and kind!="G") and rel not in row:
                raise ValueError("missing "+rel+" "+key)
            if rel in row and kind not in sources:
                raise ValueError("wrong relation "+key)
        for rel in LINKS:
            for parent in row.get(rel,[]):
                if parent not in data or parent[0] != RULES.get(rel,("",kind))[1]:
                    raise ValueError(f"{key} {rel} {parent}")
                incoming.add(parent)
    TopologicalSorter({k:refs(v) for k,v in data.items()}).prepare()
    for k in data:
        if k[0] in "GU" and k not in incoming:
            raise ValueError("unused "+k)
        if k[0]=="R" and not any(k in v.get("satisfies",[]) for v in data.values()):
            raise ValueError("no design "+k)
    return data


def cases_for(data,key):
    seen = set()
    todo = [key]
    while todo:
        k = todo.pop()
        if k in seen:
            continue
        seen.add(k)
        todo.extend(refs(data[k]))
    if key.startswith("G-"):
        # Descend through goals only, avoiding unrelated siblings.
        goals = {key}
        while True:
            more = {k for k,v in data.items() if k.startswith("G-") and refs(v)&goals} - goals
            if not more:
                break
            goals.update(more)
        seen = {k for k,v in data.items() if k.startswith("U-") and refs(v)&goals}
    return {n for k in seen for n in data[k].get("cases",[])}


def read(root,path):
    return (root/path).read_text(encoding="utf-8-sig")


def guide(text):
    result = {}
    for i,line in enumerate(text.splitlines(),1):
        match = re.match(r"^\| (\d+) .*?\]\(\.\./((?:tests|eng)/[^)# ]+)\)",line)
        if match:
            n = int(match[1])
            if n in result:
                raise ValueError(f"duplicate guide row {n}")
            result[n] = (match[2],i)
    return result


def calls(root):
    for node in nodes(root):
        if node.type == "invocation_expression":
            yield re.sub(r"\s+","",node.text.decode()),node.start_point.row+1


def evidence(root):
    tables = [guide(read(root,f"docs/use-cases{lang}.md")) for lang in ("",".ja")]
    samples = parse(read(root,"site/Scenarios/Samples.cs"))
    registered = [int(m[1]) for node in nodes(samples) if node.type=="member_access_expression"
                  and (m:=re.fullmatch(r"Case(\d+)\.Example\.Run",node.text.decode()))]
    if not registered or registered != list(range(1,len(registered)+1)) or any(
            sorted(t)!=registered for t in tables):
        raise ValueError("Samples/guide numbering")
    result, cached = {}, {}
    for n in registered:
        test = tables[0][n][0]
        if test != tables[1][n][0] or ".." in Path(test).parts:
            raise ValueError(f"test link {n}")
        if test not in cached:
            source = read(root,test)
            cached[test] = list(calls(parse(source))) if test.endswith(".cs") else []
        lines = [i for expr,i in cached[test] if expr==f"UseCase.Verified({n})"]
        external = n==39 and test=="eng/verify_usage.py"
        if external and not any(isinstance(x,ast.FunctionDef) and x.name=="verify_usage"
                                for x in ast.parse(read(root,test)).body):
            raise ValueError("missing external verifier")
        if len(lines)!=1 and not external:
            raise ValueError(f"test registration {n} {test}")
        path = f"site/Scenarios/Case{n:02}.cs"
        tree = parse(read(root,path))
        if not any(x.type=="file_scoped_namespace_declaration" and
                   x.child_by_field_name("name").text.decode()==f"Scenarios.Case{n:02}"
                   for x in nodes(tree)):
            raise ValueError(f"wrong scenario namespace {n}")
        if not any(x.type=="method_declaration" and x.child_by_field_name("name").text==b"Run"
                   for x in nodes(tree)):
            raise ValueError(f"missing Run {n}")
        uses = {x.child_by_field_name("name").text.decode().split("<")[0] for x in nodes(tree)
                if x.type=="member_access_expression" and x.child_by_field_name("name")}
        result[n] = dict(test=test,registration=lines or None,example=path,
                         guides={path:t[n][1] for path,t in zip(
                             ("docs/use-cases.md","docs/use-cases.ja.md"),tables)},members=sorted(uses))
    return result


def declarations(root,requested):
    result = {k:[] for k in requested}
    for file in sorted((root/"src/StructuralView").rglob("*.cs")):
        if {"bin","obj"} & set(file.relative_to(root).parts):
            continue
        source = file.read_text(encoding="utf-8-sig")
        if not any(k.split(".")[1] in source for k in requested):
            continue
        for x in nodes(parse(source)):
            if x.type not in ("method_declaration","property_declaration"):
                continue
            if not any(c.type=="modifier" and c.text==b"public" for c in x.children):
                continue
            owner = x.parent.parent
            if not owner or not owner.child_by_field_name("name"):
                continue
            key = owner.child_by_field_name("name").text.decode()+"."+x.child_by_field_name("name").text.decode()
            if key in result:
                result[key].append([file.relative_to(root).as_posix(),x.start_point.row+1,x.end_point.row+1])
    return result


def bind(data,catalog,decl):
    links = {}
    for k,row in data.items():
        ids = cases_for(data,k)
        if ids-set(catalog):
            raise ValueError("unknown case "+k)
        for api in row.get("api",[]):
            used = sorted(i for i in ids if api.split(".")[1] in catalog[i]["members"])
            if not decl.get(api) or not used:
                raise ValueError("missing declaration or example "+api)
            links.setdefault(api,{})[k] = used
    return links


def context(data,catalog,decl,links,ids):
    selected = {k for k in data if cases_for(data,k)&ids}
    while True:
        more = {p for k in selected for p in refs(data[k]) if p.startswith("G-")}-selected
        if not more:
            break
        selected.update(more)
    return dict(intent={k:data[k] for k in sorted(selected)},
                evidence={n:{k:v for k,v in catalog[n].items() if k!="members"} for n in sorted(ids)},
                api={a:decl[a] for a in links if selected & links[a].keys()})


def delta(old,new):
    result = {}
    for k in sorted(old.keys()|new.keys()):
        a,b = [sorted(cases_for(g,k)) if k in g else [] for g in (old,new)]
        if old.get(k)!=new.get(k) or a!=b:
            result[k] = dict(before=a,after=b)
    return result


def impact(base,data,catalog,decl,links):
    def git(*args):
        return subprocess.check_output(["git","-c","core.quotePath=false",*args],cwd=ROOT).decode("utf-8-sig")
    if base.startswith("-"):
        raise ValueError("expected Git revision")
    base = git("rev-parse","--verify",base+"^{commit}").strip()
    files = git("diff","--name-only","--no-renames",base,"--").splitlines()
    out = {}
    for path in files:
        if path == MODEL.relative_to(ROOT).as_posix():
            if git("ls-tree","--name-only",base,"--",path):
                out[path] = delta(graph(git("show",base+":"+path)),data)
            else:
                out[path] = {"review":"new model"}
            continue
        direct = [n for n,v in catalog.items() if path in (v["test"],v["example"])]
        if direct:
            out[path] = {"registered_file":direct}
        elif path in ("docs/use-cases.md","docs/use-cases.ja.md"):
            old = guide(git("show",base+":"+path))
            new = guide(read(ROOT,path))
            out[path] = {"review":"review wording separately",
                         "changed_links":[i for i in sorted(old.keys()|new.keys())
                                          if old.get(i,(None,))[0]!=new.get(i,(None,))[0]]}
        elif path.startswith("src/") and path.endswith(".cs"):
            before = git("show",base+":"+path) if git("ls-tree","--name-only",base,"--",path) else ""
            after = read(ROOT,path) if (ROOT/path).exists() else ""
            tokens = changed(before,after)
            out[path] = {"review":"syntax candidates only",
                         "candidate_cases":{n:sorted(tokens & set(v["members"])) for n,v in catalog.items()
                                            if tokens.intersection(v["members"])},
                         "api_in_file":{a:links[a] for a,loc in decl.items() if any(x[0]==path for x in loc)}}
        else:
            out[path] = {"review":"unmapped"}
    for path,info in out.items():
        if path == MODEL.relative_to(ROOT).as_posix():
            continue
        ids = set(info.get("registered_file",[])) | set(info.get("candidate_cases",{}))
        ids.update(info.get("changed_links",[]))
        for designs in info.get("api_in_file",{}).values():
            for uses in designs.values():
                ids.update(uses)
        info["knowledge"] = sorted(k for k in data if cases_for(data,k)&ids)
        info["review_tests"] = sorted({catalog[n]["test"] for n in ids if n in catalog})
    return out


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    mode = cli.add_mutually_exclusive_group()
    mode.add_argument("--case",type=int)
    mode.add_argument("--base",help="tracked Git changes against a revision")
    mode.add_argument("--view",action="store_true")
    args = cli.parse_args()
    data = graph(MODEL.read_text(encoding="utf8"))
    catalog = evidence(ROOT)
    decl = declarations(ROOT,{a for v in data.values() for a in v.get("api",[])})
    links = bind(data,catalog,decl)
    for n,row in catalog.items():
        row["possible_api"] = sorted(a for a in decl if a.split(".")[1] in row["members"])
    if args.view:
        print("# StructuralView 開発情報\n")
        for k,v in data.items():
            print(f"- **{k}** {v['text']} ({v['origin']})",", ".join(sorted(refs(v))))
        for i,row in catalog.items():
            print(f"- [例 {i}]({row['example']}) · [検証先]({row['test']})")
        return
    if args.case is not None:
        if args.case not in catalog:
            cli.error("unknown case")
        report = context(data,catalog,decl,links,{args.case})
    elif args.base:
        report = impact(args.base,data,catalog,decl,links)
    else:
        report = dict(nodes=len(data),cases=len(catalog),cases_with_api_name=sum(bool(v["possible_api"]) for v in catalog.values()),external=[i for i,r in catalog.items()
                      if not r["registration"]],api_candidates=links)
    print(json.dumps(report,ensure_ascii=False,indent=2))


if __name__=="__main__":
    main()

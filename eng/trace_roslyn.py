"""Optional semantic evidence. No calls into this module from the default trace path."""
from collections import defaultdict
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

PROJECTS = ("src/StructuralView", "src/StructuralView.Editing", "src/StructuralView.Validation",
            "site/Scenarios", "examples/Workflows", "examples/EditingDomain",
            "tests/ValidationContracts", "tests/EditingContracts",
            "tests/StructuralView.EngineRegression", "tests/StructuralView.GraphRegression")


def fingerprint(root, sdk):
    digest = sha256(sdk.encode())
    paths = {root / "eng/trace_roslyn.py"}
    for pattern in ("*.props", "*.targets", "global.json", "NuGet.Config"):
        paths.update(root.glob(pattern))
    for folder in ("src", "site/Scenarios", "site/Playground.Core", "tests", "examples", "eng/PlaygroundApi"):
        for path in (root / folder).rglob("*"):
            if not {"obj", "bin"}.intersection(path.relative_to(root).parts) and path.is_file():
                paths.add(path)
    for path in sorted(paths):
        digest.update(path.relative_to(root).as_posix().encode() + b"\0" + sha256(path.read_bytes()).digest())
    return digest.hexdigest()


def analyze(root):
    sdk = subprocess.check_output(["dotnet", "--version"], cwd=root, text=True).strip()
    key = fingerprint(root, sdk)
    home = root / "artifacts/trace"
    home.mkdir(parents=True, exist_ok=True)
    cache = home / "roslyn.json"
    if cache.exists():
        data = json.loads(cache.read_bytes())
        if data["key"] == key:
            return data
    # Keep generated sources and references isolated from normal builds and older checkouts.
    with TemporaryDirectory(dir=home) as temp:
        folder = Path(temp)
        for project in PROJECTS:
            with (folder / (Path(project).name + ".inputs.json")).open("wb") as inputs:
                subprocess.run(["dotnet", "build", project, "-m:1", "-t:Build", "-c", "Release",
                                "-p:TargetFramework=net10.0", "--artifacts-path", temp,
                                "-p:EmitCompilerGeneratedFiles=true", "-getItem:ReferencePath,Compile",
                                "-getProperty:DefineConstants,LangVersion,AssemblyName,OutputType,CompilerGeneratedFilesOutputPath"],
                               cwd=root, stdout=inputs, check=True)
        subprocess.run(["dotnet", "run", "--project", "eng/PlaygroundApi", "-c", "Release", "--", "--trace", temp],
                       cwd=root, check=True)
        data = dict(json.loads((folder / "source.json").read_bytes()), key=key, sdk=sdk,
                    members=json.loads((folder / "members.json").read_bytes()))
        if key != fingerprint(root, sdk):
            raise ValueError("解析中にソースが変わりました。再実行してください。")
        result = folder / cache.name
        result.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
        result.replace(cache)
        return data


def integrate(graph, data):
    nodes, edges = graph["nodes"], graph["edges"]
    graph["roslyn"] = dict(sdk=data["sdk"], key=data["key"], declarations=len(data["members"]))
    bindings = defaultdict(set)
    observed = defaultdict(set)
    guides = {"example:" + e["source"].split(":")[1]: nodes[e["target"]]["title"]
              for e in edges if e["relation"] == "案内する API"}

    def add(key, kind, title, site):
        nodes[key] = dict(kind=kind, title=title, path=site.get("File", ""), line=site.get("Line", 0))
        return key

    def bind(target, site, kind):
        path = site["File"]
        case = re.fullmatch(r"site/Scenarios/Case(\d+)\.cs", path)
        if case and "example:" + case[1] in nodes:
            origin = "example:" + case[1]
        elif path.startswith("tests/"):
            origin = "test:" + path
            if origin not in nodes:
                add(origin, "test", path, site | {"Line": 0})
        else:
            origin = add("consumer:" + path, "consumer", path, site | {"Line": 0})
        bindings[origin, target, kind].add(site["Line"])
        name = target.split("(", 1)[0].rsplit(".", 1)[-1].split("`")[0]
        if guides.get(origin) in (name, name.removesuffix("Attribute")):
            observed[origin].add(target)

    for symbol, member in data["members"].items():
        key = add("member:" + symbol, "member", member["Signature"], data["declarations"].get(symbol, {}))
        for hit in member["Uses"]:
            bind(key, hit, hit["Kind"])
        if not member["Uses"]:
            graph["issues"].append([key, "掲載例の参照なし。公開契約と外部利用を確認"])
    for item in data.get("features", []):
        key = add("feature:" + item["Id"], "member", item["Signature"], {})
        bind(key, item["Site"], item.get("Kind", "call"))
    for item in data["models"]:
        key = add("model:" + item["Id"], "model", item["Signature"], {})
        bind(key, item["Site"], "model")
    for symbol, item in data["review"].items():
        key = add("internal:" + symbol, "internal", item["Signature"], item["Declaration"])
        if not item["Tests"]:
            graph["issues"].append([key, "本体・内部アクセス可能なテストで静的参照なし。動的参照などを確認"])
        for hit in item["Tests"]:
            test = "test:" + hit["File"]
            if test not in nodes:
                add(test, "test", hit["File"], hit | {"Line": 0})
            bindings[test, key, "test"].add(hit["Line"])
    for origin in guides:
        if not observed[origin]:
            graph["issues"].append([origin.replace("example:", "case:"), "案内する API 名の静的参照なし。間接利用や改名を確認"])
    for (origin, target, kind), lines in sorted(bindings.items()):
        edges.append(dict(source=origin, target=target, evidence="roslyn", relation=kind, lines=sorted(lines),
                          guided=target in observed[origin]))

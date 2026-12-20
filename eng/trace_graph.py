"""Derive a local graph from the working tree. Never persist a second requirements ledger."""
from collections import Counter
import json
from pathlib import Path
import re
import subprocess

from product_review import values
from design_context import SOURCE, TEST
from verify_cases import PACKAGE_CASE
from verify_pr import REPO

DESIGN = "docs/design.ja.md"
CASES = "docs/use-cases.ja.md"
SCENARIOS = "site/Scenarios"
CASE_LINK = re.compile(r"\]\(\.\./site/Scenarios/Case(\d+)\.cs\)")
GOALS = "| 採用目的 | 現場で起こる問題 | 導入後に確かめること | 利用例 |"
SCOPE = "| 判断の対象 | StructuralView が提供するもの | アプリが決めて実行すること |"


def plain(s):
    return re.sub(r"\[([^]]+)\]\([^)]+\)", r"\1", s).replace("**", "").replace("`", "").strip()


def table(lines, header):
    try:
        start = lines.index(header) + 2
    except ValueError:
        raise ValueError(f"{DESIGN} の表を確認してください。{header}") from None
    for i in range(start, len(lines)):
        line = lines[i]
        if not line.startswith("|"):
            break
        cells = [plain(s) for s in line.strip("|").split("|")]
        if len(cells) != header.count("|") - 1:
            raise ValueError(f"{DESIGN}:{i+1} 表の列数を確認してください")
        yield i + 1, cells


def goals(lines):
    for i, (name, issue, check, numbers) in table(lines, GOALS):
        ids = [s.strip() for s in numbers.split(",") if s.strip()]
        if any(not re.fullmatch(r"\d{2,}", n) for n in ids) or len(set(ids)) != len(ids):
            raise ValueError(f"{DESIGN}:{i} 利用例の番号または重複を確認してください")
        yield i, name, issue, check, ids


def cases(lines):
    seen = set()
    for i, line in enumerate(lines, 1):
        if not re.match(r"\|\s*\d", line):
            continue
        n, title, requirement, test = (s.strip() for s in line.strip("|").split("|"))
        api = re.search(r"\[`(\w+)`\]\(", requirement)
        target = re.fullmatch(r"\[[^]]+\]\(\.\./((?:tests/[\w.]+/[\w.]+\.cs|eng/verify_usage\.py))\)", test)
        if not api or not target or n in seen or not re.fullmatch(r"\d{2,}", n):
            raise ValueError(f"{CASES}:{i} 番号・API・検証先を確認してください")
        seen.add(n)
        yield i, n, title, plain(requirement.split(" · ")[0]), api[1], target[1]


def references(design, use_cases):
    # Compare by goal name, example number, API name and path. Line numbers drift.
    links = set()
    for _, code, _, concept, rule, names in values(design):
        links.update(("価値の検証", code, path) for path in TEST.findall(rule))
        links.add(("提供価値", code, concept))
        links.update(("基本概念", concept, name) for name in names)
    if GOALS in design:
        for _, name, _, _, ids in goals(design):
            links.update(("目的", name, n) for n in ids)
    heading = ""
    for line in design:
        if line.startswith("#"):
            heading = line.lstrip("# ")
        links.update(("設計の節", heading, n) for n in CASE_LINK.findall(line))
    for _, n, title, _, api, test in cases(use_cases):
        links.update([("利用例", title, n), ("API", api, n), ("検証先", test, n)])
    return links


def build(root, revision, dirty=False):
    def read(path):
        if not (root / path).resolve().is_relative_to(root.resolve()):
            raise ValueError(f"リポジトリ外の参照です。{path}")
        return (root / path).read_text(encoding="utf-8-sig")

    design = read(DESIGN).splitlines()
    rows = list(cases(read(CASES).splitlines()))
    known = {n for _, n, *_ in rows}
    if not known:
        raise ValueError(f"{CASES} の利用例がありません")
    nodes, edges, issues = {}, [], []
    scope = [cells for _, cells in table(design, SCOPE)]
    if not scope:
        raise ValueError(f"{DESIGN} の責務の表がありません")

    def node(key, kind, title, path="", line=0, **data):
        nodes[key] = dict(kind=kind, title=title, path=path, line=line, **data)
        return key

    def edge(a, b, relation, evidence="document"):
        edges.append(dict(source=a, target=b, relation=relation, evidence=evidence))

    def connect(ids, key, reverse=False):
        for n in ids:
            if n not in known:
                issues.append([key, f"一覧にない例 {n} を参照。番号変更か廃止かを確認"])
            elif reverse:
                edge("case:"+n, key, "設計根拠")
            else:
                edge(key, "case:"+n, "利用例")

    for i, name, issue, check, ids in goals(design):
        key = node(f"goal:{i}", "goal", name, DESIGN, i, issue=issue, check=check)
        connect(ids, key)
        if not known.intersection(ids):
            issues.append([key, "利用例のない目的。具体例の不足か目的の廃止かを確認"])
    if not nodes:
        raise ValueError(f"{DESIGN} の採用目的がありません")

    by_name = {n["title"]: k for k, n in nodes.items()}

    def test_node(path):
        key = "test:" + path
        if key not in nodes:
            node(key, "test", path, path)
            if not (root / path).is_file():
                issues.append([key, "検証先がありません。移動先と代替テストを確認"])
        return key

    for i, code, title, concept, rule, names in values(design):
        value = node("value:" + code, "value", title, DESIGN, i)
        topic = node("concept:" + concept, "concept", concept, DESIGN, i, text=plain(rule))
        for path in TEST.findall(rule):
            edge(topic, test_node(path), "価値の検証")
        edge(value, topic, "基本概念")
        for name in names:
            if name not in by_name:
                raise ValueError(f"{DESIGN}:{i} 未登録の採用目的 {name}")
            edge(topic, by_name[name], "採用目的")

    heading = ""
    for i, line in enumerate(design, 1):
        if line.startswith("#"):
            heading = line.lstrip("# ")
        ids = CASE_LINK.findall(line)
        sources = SOURCE.findall(line)
        if not ids and not sources:
            continue
        key = node(f"design:{i}", "design", heading + f" · L{i}", DESIGN, i, text=plain(line))
        connect(ids, key, True)
        for path in TEST.findall(line):
            edge(key, test_node(path), "設計の検証")
        for symbol, path in sources:
            code = read(path).splitlines() if (root / path).is_file() else []
            pos = next((j for j, s in enumerate(code, 1) if re.search(rf"\b{symbol}\b", s)), 0)
            dest = node(f"symbol:{path}:{symbol}", "symbol", symbol, path, pos)
            edge(key, dest, "実装参照")
            if not pos:
                issues.append([dest, "設計文書の識別子が見つかりません。移動・改名を確認"])

    expected = json.loads(read("site/expected.json"))["ja-JP"]
    registry = re.findall(r"Case(\d+)\.Example\.Run", re.sub(r"//[^\n]*|/\*.*?\*/", "",
                          read(SCENARIOS + "/Samples.cs"), flags=re.S))
    files = {p.stem[4:] for p in (root / SCENARIOS).glob("Case*.cs") if p.stem[4:].isdigit()}
    for n in sorted((files | set(registry) | {k for k in expected if k.isdigit()}) - known):
        issues.append(["", f"例 {n} が一覧外です。実行例・登録・期待出力を照合"])
    for line, n, title, requirement, api, path in rows:
        key = node("case:"+n, "case", f"{n}　{title}", CASES, line)
        req = node("requirement:"+n, "requirement", requirement, CASES, line)
        edge(key, req, "期待結果")
        edge(req, node("api:"+api, "api", api), "案内する API")
        test = read(path) if (root / path).is_file() else ""
        marker = (r"^def verify_usage\(" if int(n) == PACKAGE_CASE else
                  rf"^\s*UseCase\.Verified\({int(n)}\);")
        pos = next((j for j, s in enumerate(test.splitlines(), 1) if re.match(marker, s)), 0)
        edge(req, test_node(path), "回帰検査")
        nodes[req]["registration"] = pos
        if not pos:
            issues.append([key, "検証の登録または導入検査の入口を確認"])
        if registry.count(n) != 1:
            issues.append([key, "Samples.cs の登録漏れ・重複を確認"])
        scenario = f"{SCENARIOS}/Case{n}.cs"
        code = read(scenario).splitlines() if n in files else []
        hits = [j for j, s in enumerate(code, 1) if re.search(rf"\b{api}\b", s.split("//")[0])]
        output = {k: v for k, v in expected.get(n, {}).items() if k.isdigit()}
        example = node("example:"+n, "example", f"Case{n}.cs", scenario, hits[0] if hits else 0,
                       code="\n".join(f"{j}  {code[j-1].strip()}" for j in hits), outputs=output,
                       prompt=code[0].split("|")[-1].strip() if code else "")
        edge(key, example, "実行例", "convention")
        if not hits or not output:
            issues.append([key, "実行例・API 名・記録済みの期待出力を確認"])

    # Names are search hints, never a proof of binding or call reachability.
    names = sorted({row[4] for row in rows}, key=len, reverse=True)
    token = re.compile(r"\b(" + "|".join(names) + r")(?:Attribute)?\b")
    sources = ("StructuralView", "StructuralView.Editing", "StructuralView.Validation")
    for file in sorted(f for name in sources for f in (root / "src" / name).glob("*.cs")):
        path = file.relative_to(root).as_posix()
        for i, line in enumerate(read(path).splitlines(), 1):
            if line.strip().startswith("public "):
                for name in sorted(set(token.findall(line.split("=>")[0]))):
                    decl = node(f"decl:{path}:{i}", "decl", line.strip(), path, i)
                    edge("api:"+name, decl, "同名候補", "name")

    links = Counter((a["source"], nodes[a["target"]]["kind"]) for a in edges)
    incoming = {a["target"] for a in edges}
    for key, n in nodes.items():
        if n["kind"] == "case":
            if key not in incoming:
                issues.append([key, "目的からの参照なし。必要性か関連付け漏れを確認"])
            if not links[key, "design"]:
                issues.append([key, "設計からの参照なし。理由の記載か例の統合を検討"])
        elif n["kind"] == "api" and not links[key, "decl"]:
            issues.append([key, "同名の公開宣言なし。生成コードや名称の変更を確認"])
        elif n["kind"] == "design" and key not in incoming:
            issues.append([key, "実装参照のある段落に例への直リンクなし。周辺の設計とテストを確認"])
    return dict(version=1, repo=REPO, revision=revision, dirty=dirty, nodes=nodes, edges=edges,
                scope=scope, issues=issues, removed=[])


def render(graph, directory):
    data = json.dumps(graph, ensure_ascii=False, indent=2)
    template = Path(__file__).with_name("trace_view.html").read_text(encoding="utf-8")
    page = template.replace("<!--GRAPH-->", data.replace("<", r"\u003c"))
    directory.mkdir(parents=True, exist_ok=True)
    (directory / "graph.json").write_text(data + "\n", encoding="utf-8")
    (directory / "index.html").write_text(page, encoding="utf-8")


def generate(root, base, roslyn=False, proposal=None):
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=root, encoding="utf-8").strip()

    graph = build(root, git("rev-parse", "HEAD"), bool(git("status", "--porcelain")))
    if base:
        sha = git("rev-parse", "--verify", "--end-of-options", base+"^{commit}")
        graph["base"] = sha
        old = references(*(git("show", sha+":"+p).splitlines() for p in (DESIGN, CASES)))
        now = references(*((root / p).read_text(encoding="utf-8-sig").splitlines() for p in (DESIGN, CASES)))
        graph["removed"] = sorted(old - now)
    if proposal is not None:
        from trace_proposal import integrate as add_proposal
        add_proposal(graph, root, proposal.read_text(encoding="utf-8-sig"))
    if roslyn:
        from trace_roslyn import analyze, integrate
        integrate(graph, analyze(root))
    directory = root / "artifacts/trace"
    render(graph, directory)
    print(f"{directory / 'index.html'}  |  {len(graph['nodes'])} nodes, {len(graph['edges'])} edges, "
          f"{len(graph['issues'])} review items, {len(graph['removed'])} removed references")

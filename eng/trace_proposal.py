"""Read the acceptance table from a local issue export. Never count it as shipped coverage."""
import re

HEADER = "| 要件 | ゴール | 受入条件 | 関連例 | 検証先 |"


def integrate(graph, root, markdown):
    lines = [s.strip() for s in markdown.splitlines()]
    if lines.count(HEADER) != 1:
        raise ValueError(f"要件表を一つ指定してください。{HEADER}")
    start = lines.index(HEADER) + 1
    if start >= len(lines) or not re.fullmatch(r"\|(?:\s*:?-{3,}:?\s*\|){5}", lines[start]):
        raise ValueError("要件表の区切りを確認してください")
    nodes = graph["nodes"]

    def link(origin, target, relation):
        graph["edges"].append(dict(source=origin, target=target, relation=relation, evidence="proposal"))

    count = 0
    for number, line in enumerate(lines[start+1:], start+2):
        if not line:
            break
        cells = [s.strip() for s in line[1:-1].split("|")]
        if not (line.startswith("|") and line.endswith("|") and len(cells) == 5 and all(cells)):
            raise ValueError(f"要件表 L{number} は 5 列必要です")
        code, goal, check, related, path = cells
        key = "proposal:" + code
        if not re.fullmatch("[A-Z][A-Z0-9-]*[0-9]", code) or key in nodes:
            raise ValueError(f"要件 ID または重複を確認してください。L{number}")
        nodes[key] = dict(kind="proposal", title=f"{code}　{goal}", text=check, path="", line=0)
        ids = [] if related == "なし" else [x.strip() for x in related.split(",")]
        if len(set(ids)) != len(ids) or any("case:"+n not in nodes for n in ids):
            raise ValueError(f"{code} の関連例が不明または重複しています")
        for n in ids:
            link(key, "case:"+n, "関連例")
        if path == "未登録":
            graph["issues"].append([key, "提案の検証先が未登録"])
        else:
            if not re.fullmatch(r"[\w.-]+(?:/[\w.-]+)+", path) or set(path.split("/")) & {".", ".."}:
                raise ValueError(f"{code} の検証先はリポジトリ相対パスで指定してください")
            file = root / path
            if not file.resolve().is_relative_to(root.resolve()):
                raise ValueError(f"{code} の検証先がリポジトリ外です")
            if not file.is_file():
                graph["issues"].append([key, f"この版に検証先がありません。{path}"])
            else:
                target = "test:" + path
                nodes.setdefault(target, dict(kind="test", title=path, path=path, line=0))
                link(key, target, "検証先候補")
        count += 1
    if not count:
        raise ValueError("要件表にデータがありません")

"""Summarize XPlat coverage for the library and generator. Missing data fails CI."""
from collections import defaultdict
from pathlib import Path
import re
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]


def assembly(project):
    file = ROOT / "src" / project / (project + ".csproj")
    return ET.parse(file).findtext(".//AssemblyName", default=project)


def summarize(report, target, *, editing=False, validation=False):
    pending = {assembly("StructuralView"), assembly("StructuralView.Generator")}
    if editing:
        pending.add(assembly("StructuralView.Editing"))
    if validation:
        pending.add(assembly("StructuralView.Validation"))
    rows = [f"## {target} の検査範囲", "", "| アセンブリ | 行 | 分岐 |", "|---|---:|---:|"]
    gaps = []
    for package in ET.parse(report).findall("./packages/package"):
        name = package.attrib["name"]
        if name not in pending:
            continue
        pending.remove(name)
        rates = [float(package.attrib[k]) for k in ("line-rate", "branch-rate")]
        if not all(0 < x <= 1 for x in rates):
            raise ValueError(f"{name} の実行を確認できません {rates}")
        rows.append(f"| {name} | {rates[0]:.1%} | {rates[1]:.1%} |")
        files = defaultdict(dict)
        for cls in package.findall("./classes/class"):
            source = cls.attrib["filename"].replace("\\", "/")
            lines = files[source.split("/src/")[-1]]
            for line in cls.findall("./lines/line"):
                number = int(line.attrib["number"])
                hits = int(line.attrib["hits"])
                ratio = re.search(r"\((\d+)/(\d+)\)", line.attrib.get("condition-coverage", ""))
                covered, total = map(int, ratio.groups()) if ratio else (0, 0)
                previous = lines.get(number, (0, 0, 0))
                lines[number] = (max(hits, previous[0]), max(covered, previous[1]), max(total, previous[2]))
        if not any(hits for lines in files.values() for hits, _, _ in lines.values()):
            raise ValueError(f"{name} の実行行がありません。")
        for source, lines in files.items():
            missing = sum(1 for hits, _, _ in lines.values() if not hits)
            branches = [(n, total - covered) for n, (_, covered, total) in lines.items() if total > covered]
            gaps.append((sum(count for _, count in branches), missing, name, source, sorted(branches)))
    if pending:
        raise ValueError(f"未計測のアセンブリ {sorted(pending)}")
    rows.extend(["", "この検査で未実行の分岐が多いファイルを最大 20 件示します。"
                 "同じ行をまとめた概数です。生成コードも含みます。",
                 "", "| アセンブリ | ファイル | 未実行の分岐 | 未実行の行 | 分岐の行番号（先頭 12 件） |",
                 "|---|---|---:|---:|---|"])
    for count, missing, name, source, branches in sorted(gaps, reverse=True)[:20]:
        if count or missing:
            numbers = ", ".join(str(n) for n, _ in branches[:12])
            rows.append(f"| {name} | {source} | {count} | {missing} | {numbers} |")
    return "\n".join(rows) + "\n"

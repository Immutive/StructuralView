"""通常のコンソール検査を全件実行し、対象ランタイムごとに計測結果を統合する。"""
from pathlib import Path
import json
import os
import subprocess
import sys
import tempfile
from xml.etree import ElementTree as ET

from coverage_summary import summarize
from check import ARTIFACTS, ROOT

sys.path.insert(0, str(ROOT / "eng"))
from verify import AOT_PROJECT, ORDER_GUIDES, PROJECTS, SOLUTION
from verify_cases import PACKAGE_CASE, check_report, index
from verify_matrix import TARGETS, check_targets, check_runtime


def check_rates(report):
    limits = {"Immutive.StructuralView": (.90, .80), "Immutive.StructuralView.Generator": (.95, .85)}
    for package in ET.parse(report).findall("./packages/package"):
        name = package.get("name")
        if name in limits:
            for metric, threshold in zip(("line-rate", "branch-rate"), limits.pop(name)):
                rate = float(package.attrib[metric])
                if not threshold <= rate <= 1:
                    raise ValueError(f"{name} {metric} {rate:.2%}、下限 {threshold:.0%}")
    if limits:
        raise ValueError(f"カバレッジがありません {sorted(limits)}")


def measure(tool, output, target, cases):
    directory = output / target
    directory.mkdir()
    aggregate = directory / "coverage.json"
    seen = set()
    projects = [p for p in PROJECTS if p.parent.parent.name == "tests" and p.stem != AOT_PROJECT]
    # 生成器は実行時に参照されるプロジェクトが限られる。最初に採取して統合対象に残す。
    projects.sort(key=lambda p: p.stem != "StructuralView.GeneratorTests")
    for i, project in enumerate(projects):
        check_targets(project)
        binary = project.parent / "bin/Release" / target / (project.stem + ".dll")
        check_runtime(binary, target)
        report = directory / (project.stem + ".tsv")
        args = f'--roll-forward LatestPatch "{binary}"'
        if project.stem == "OrderExample":
            args += " " + " ".join(ORDER_GUIDES)
        merge = ["--merge-with", aggregate] if i else []
        print(f"{target} {project.stem}", flush=True)
        # PDB のパスはビルド時に /_/ に正規化される。ローカルの同名ファイルを必須にしない。
        subprocess.run([tool, binary, "--target", "dotnet", "--targetargs", args,
                        "--exclude-assemblies-without-sources", "None", "--include", "[Immutive.StructuralView*]*",
                        "--format", "json", "--format", "cobertura", "--output", str(directory) + os.sep, *merge],
                       cwd=ROOT, env=dict(os.environ, STRUCTURALVIEW_TEST_REPORT=str(report)), check=True)
        seen.update(check_report(cases, project.parent, target, report))
    missing = set(cases) - seen - {PACKAGE_CASE}
    if missing:
        raise ValueError(f"計測していない利用場面 {sorted(missing)}")
    if set(json.loads(aggregate.read_text(encoding="utf-8-sig"))) != {
        "Immutive.StructuralView.dll", "Immutive.StructuralView.Generator.dll", "Immutive.StructuralView.Editing.dll",
        "Immutive.StructuralView.Validation.dll"
    }:
        raise ValueError("本体・生成器・Editing・Validation の計測範囲が一致しません。")
    results = directory / "coverage.cobertura.xml"
    check_rates(results)
    return summarize(results, target, editing=True, validation=True)


def main():
    home = ARTIFACTS / "console"
    home.mkdir(parents=True, exist_ok=True)
    output = Path(tempfile.mkdtemp(prefix="run-", dir=home))
    cases = index(ROOT)
    subprocess.run(["dotnet", "build", SOLUTION, "-c", "Release", "-warnaserror", "-m:2"], cwd=ROOT, check=True)
    with tempfile.TemporaryDirectory() as folder:
        subprocess.run(["dotnet", "tool", "install", "coverlet.console", "--version", "6.0.4",
                        "--tool-path", folder], cwd=ROOT, check=True)
        tool = Path(folder) / "coverlet"
        summary = "\n".join(measure(tool, output, target, cases) for target in TARGETS)
        (output / "summary.md").write_text(summary, encoding="utf-8")
        print(summary)


if __name__ == "__main__":
    main()

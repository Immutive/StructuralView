"""実行形式のテストを明示的に起動し、別の作業場所で実パッケージを検証する。"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import re
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from design_context import check_design
from verify_cases import PACKAGE_CASE, check_report, index
from verify_docs import verify_docs
from verify_matrix import TARGETS, check_targets, launch
from verify_sdk10 import verify_sdk10
from verify_distribution import verify_distribution
from check_repository import check_project_list, check_repository

ROOT = Path(__file__).resolve().parents[1]
SOLUTION = ROOT / "StructuralView.slnx"
PROJECTS = [ROOT / p.attrib["Path"] for p in ET.parse(SOLUTION).iter("Project")]
PACKAGE_ID = "Immutive.StructuralView"
EXAMPLE = Path("examples/OrderReview")
ORDER_GUIDES = ("docs/overview.md", "docs/overview.ja.md")
TREE = Path("examples/OrderTree")
COMPOSITION = Path("examples/ViewComposition")
AOT_PROJECT = "StructuralView.AotSmoke"


def run(*command, cwd=ROOT, env=None):
    print("$", *command, flush=True)
    subprocess.run(command, check=True, cwd=cwd, env=env)


def contracts(cases):
    projects = [p for p in PROJECTS if p.parent.parent.name == "tests" and p.stem != AOT_PROJECT]
    for project in projects:
        check_targets(project)
    for target in TARGETS:
        executed = set()
        for project in projects:
            args = ORDER_GUIDES if project.stem == "OrderExample" else ()
            with tempfile.TemporaryDirectory() as folder:
                report = Path(folder) / "cases.tsv"
                dll = project.parent / "bin/Release" / target / (project.stem + ".dll")
                run(*launch(dll, target), *args,
                    env=dict(os.environ, STRUCTURALVIEW_TEST_REPORT=str(report)))
                executed.update(check_report(cases, project.parent, target, report))
        missing = set(cases) - executed - {PACKAGE_CASE}
        if missing:
            raise RuntimeError(f"{target} 実行プロジェクトのない利用場面 {sorted(missing)}")
        print(f"{target} コンソール {len(projects)} 本、利用場面 {len(executed)} 件を確認しました。", flush=True)


def verify_package(feed, source=ROOT, *, online=False):
    run("dotnet", "pack", "src/StructuralView", "-c", "Release", "--no-build",
        "-warnaserror", "-o", feed, cwd=source)
    if (source / "eng/verify_distribution.py").is_file():
        verify_distribution(next(feed.glob("*.nupkg")), source, online=online)
    return check_package(feed, source)


def check_package(feed, source=ROOT):
    package, = feed.glob("*.nupkg")
    with ZipFile(package) as archive:
        metadata = ET.fromstring(archive.read(PACKAGE_ID + ".nuspec"))
        if metadata.findall(".//{*}dependency"):
            raise RuntimeError("実行時依存パッケージを検出しました。")
        # 古いタグの再検査だけは、その版で配布した二つの名前を使う。
        assembly = "StructuralView" if source != ROOT and metadata.findtext(".//{*}version") in (
            "0.1.0", "0.2.0") else PACKAGE_ID
        for name in [f"lib/net10.0/{assembly}.dll", f"analyzers/dotnet/cs/{assembly}.Generator.dll"]:
            archive.getinfo(name)
        return metadata.findtext(".//{*}version")


def consume(native, *, package=None, source=ROOT):
    # ソースを参照できない別ディレクトリで、今回の nupkg だけを選択できるようにする。
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        feed = root / "feed"
        feed.mkdir()
        if package is None:
            version = verify_package(feed, source)
        else:
            shutil.copy(package, feed)
            version = check_package(feed, source)
        shutil.copy(source / "global.json", root)
        for path in [EXAMPLE, TREE, COMPOSITION, Path("tests/OrderExample")]:
            shutil.copytree(source / path, root / path, ignore=shutil.ignore_patterns("bin", "obj"))
        (root / "NuGet.Config").write_text("""<configuration>
  <packageSources>
    <clear />
    <add key="local" value="feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Immutive.StructuralView" /></packageSource>
    <packageSource key="nuget.org">
      <package pattern="Microsoft.*" /><package pattern="runtime.*" /><package pattern="System.*" />
    </packageSource>
  </packageSourceMapping>
</configuration>""", encoding="utf-8")
        args = ["-c", "Release", "-warnaserror", "-p:ConsumerVersion=" + version,
                "-p:RestorePackagesPath=" + str(root / "packages")]
        def check_output(target, executable):
            run(*executable, "out", cwd=root)
            outputs = ["order.md", "order.html"]
            # The release workflow can also validate an earlier tag.
            if (source / EXAMPLE / "OrderLayouts.cs").is_file():
                outputs += ["tables.md", "tables.html"]
            for name in outputs:
                if (root / "out" / name).read_text(encoding="utf-8") != (source / EXAMPLE / name).read_text(encoding="utf-8"):
                    raise RuntimeError(f"{target} の実行結果と {name} が一致しません。")

        if native:
            resources = None
            if (source / "eng/package-resources").is_dir():
                from verify_guides import stage_resources
                resources = stage_resources(root, source)
            for target in TARGETS:
                output = root / "native" / target
                run("dotnet", "publish", EXAMPLE, *args, "-r", "linux-x64", "-f", target,
                    "-p:PublishAot=true", "-o", output, cwd=root)
                check_output(f"Native AOT {target}", [output / "OrderReview"])
                if resources:
                    labels = root / "resources-native" / target
                    run("dotnet", "publish", resources, *args, "-r", "linux-x64", "-f", target,
                        "-p:PublishAot=true", "-o", labels, cwd=root)
                    run(labels / "ResourceClient", cwd=root)
                print(f"{target} Native AOT のパッケージ利用例 {1 + bool(resources)} 本を確認しました。", flush=True)
        else:
            if (source / "eng/compat.py").is_file():
                run(sys.executable, source / "eng/compat.py", next(feed.glob("*.nupkg")), cwd=source)
            if source == ROOT or (source / "docs/package-usage.md").is_file():
                from verify_usage import verify_usage
                verify_usage(next(feed.glob("*.nupkg")), source)
            if source == ROOT:
                from verify_guides import verify_guides
                verify_guides(root, source, run, args, version)
            verify_sdk10(root, version, run, source / "eng/sdk10")
            for project in (EXAMPLE, TREE, COMPOSITION):
                run("dotnet", "build", project, *args, cwd=root)
            for target in TARGETS:
                for project in (TREE, COMPOSITION):
                    dll = root / project / "bin/Release" / target / (project.name + ".dll")
                    run(*launch(dll, target), cwd=root)
                check_output(target, launch(root / EXAMPLE / "bin/Release" / target / "OrderReview.dll", target))
                print(f"{target} パッケージ利用例 3 本を確認しました。", flush=True)


def preflight():
    """Run the same fast checks locally and before every contract build."""
    check_repository()
    run(sys.executable, "-m", "unittest", "discover", "-s", "eng")
    verify_docs(ROOT)
    run(sys.executable, "site/navigation.py")
    cases = index(ROOT)
    check_design(ROOT, cases)
    if cases != index(ROOT, "docs/use-cases.ja.md"):
        raise RuntimeError("日英の利用場面の番号と実行例が一致しません。")
    guides = {
        ORDER_GUIDES[0]: EXAMPLE,
        "docs/display.md": EXAMPLE,
        "docs/selection.md": EXAMPLE,
        "docs/tree.md": TREE,
        "docs/views.md": COMPOSITION,
        "docs/extensions.md": Path("tests/TypedPricing"),
        "docs/keys.md": Path("tests/StructuralView.ViewKeys"),
    }
    for document, folder in guides.items():
        examples = [(ROOT / folder / "Program.cs").read_text(encoding="utf-8")]
        if document == "docs/keys.md":
            # The declarative model comes from the compiled order tutorial. WithKey uses ViewKeys.
            from verify_usage import GUIDE, blocks
            examples.extend(blocks((ROOT / GUIDE).read_text(encoding="utf-8"), "csharp"))
        text = (ROOT / document).read_text(encoding="utf-8")
        if document in ("docs/overview.md", "docs/selection.md"):
            from verify_guides import standalone
            examples.append(standalone(text))  # Compiled and run against both target frameworks.
        if folder == TREE and (ROOT / TREE / "order.txt").read_text(encoding="utf-8") not in text:
            raise RuntimeError("ツリーの出力例とテストデータが一致しません。")
        for code in re.findall(r"```csharp\n(.*?)```", text, re.S):
            if not any(code.strip() in example for example in examples):
                raise RuntimeError(f"{document} のコードと注文例が一致しません。")
    for name in ORDER_GUIDES:
        overview = (ROOT / name).read_text(encoding="utf-8")
        for output in ("order.html", "order.md"):
            if (ROOT / EXAMPLE / output).read_text(encoding="utf-8") not in overview:
                raise RuntimeError(f"{name} の変更表が注文例 {output} と一致しません。")
    check_project_list(ROOT, PROJECTS)
    return cases


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--aot", action="store_true", help="Linux x64 の Native AOT で生成と手動定義を検証")
    args = parser.parse_args()
    os.environ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    cases = preflight()
    run("dotnet", "build", "src/StructuralView" if args.aot else SOLUTION,
        "-c", "Release", "-warnaserror", "-m:2")
    if args.aot:
        project = ROOT / "tests" / AOT_PROJECT / (AOT_PROJECT + ".csproj")
        check_targets(project)
        for target in TARGETS:
            output = ROOT / "artifacts/aot" / target
            run("dotnet", "publish", project, "-c", "Release", "-r", "linux-x64", "-f", target,
                "-warnaserror", "-m:1", "-o", output)
            run(output / AOT_PROJECT)
            print(f"{target} Native AOT でプロジェクト参照の検査を実行しました。", flush=True)
    else:
        contracts(cases)
    consume(args.aot)
    if not args.aot:
        # 最後の別アセンブリでの利用は、実パッケージを作ってから consume 内で実行する。
        print(f"パッケージの導入を含む利用場面 {len(cases)} 件を確認しました。")


if __name__ == "__main__":
    main()

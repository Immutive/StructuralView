"""実行形式のテストを明示的に起動し、別の作業場所で実パッケージを検証する。"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import re
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from verify_sdk10 import verify_sdk10

ROOT = Path(__file__).resolve().parents[1]
SOLUTION = ROOT / "StructuralView.slnx"
PROJECTS = [ROOT / p.attrib["Path"] for p in ET.parse(SOLUTION).iter("Project")]
PACKAGE_ID = "Immutive.StructuralView"
EXAMPLE = Path("examples/OrderReview")
TREE = Path("examples/OrderTree")
COMPOSITION = Path("examples/ViewComposition")
AOT_PROJECT = "StructuralView.AotSmoke"
FORMULA_PROJECT = "StructuralView.FormulaTests"


def run(*command, cwd=ROOT):
    print("$", *command, flush=True)
    subprocess.run(command, check=True, cwd=cwd)


def contracts():
    for project in PROJECTS:
        if project.parent.parent.name != "tests" or project.stem == AOT_PROJECT:
            continue
        metadata = ET.parse(project)
        frameworks = metadata.findtext(".//TargetFrameworks") or metadata.findtext(".//TargetFramework")
        for target in frameworks.split(";"):
            args = ["README.md"] if project.stem == "OrderExample" else []
            run("dotnet", project.parent / "bin/Release" / target / (project.stem + ".dll"), *args)

    # 一方のランタイムで作った設定を、もう一方で同じ規則として復元できるか検査する。
    binaries = ROOT / "tests" / FORMULA_PROJECT / "bin/Release"
    with tempfile.TemporaryDirectory() as folder:
        saved = Path(folder) / "gross.json"
        for writer, reader in [("net10.0", "net11.0"), ("net11.0", "net10.0")]:
            run("dotnet", binaries / writer / (FORMULA_PROJECT + ".dll"), "--save", saved)
            run("dotnet", binaries / reader / (FORMULA_PROJECT + ".dll"), "--restore", saved)


def verify_package(feed, source=ROOT):
    run("dotnet", "pack", "src/StructuralView", "-c", "Release", "--no-build",
        "-warnaserror", "-o", feed, cwd=source)
    return check_package(feed)


def check_package(feed):
    package, = feed.glob("*.nupkg")
    with ZipFile(package) as archive:
        metadata = ET.fromstring(archive.read(PACKAGE_ID + ".nuspec"))
        if metadata.findall(".//{*}dependency"):
            raise RuntimeError("実行時依存パッケージを検出しました。")
        for name in ["lib/net10.0/StructuralView.dll", "analyzers/dotnet/cs/StructuralView.Generator.dll"]:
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
            version = check_package(feed)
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
            run("dotnet", "publish", EXAMPLE, *args, "-r", "linux-x64", "-f", "net10.0",
                "-p:PublishAot=true", "-o", "native", cwd=root)
            check_output("Native AOT", [root / "native/OrderReview"])
        else:
            verify_sdk10(root, version, run, source / "eng/sdk10")
            for project in (EXAMPLE, TREE, COMPOSITION):
                run("dotnet", "build", project, *args, cwd=root)
            for target in ["net10.0", "net11.0"]:
                for project in (TREE, COMPOSITION):
                    run("dotnet", project / "bin/Release" / target / (project.name + ".dll"), cwd=root)
                check_output(target, ["dotnet", EXAMPLE / "bin/Release" / target / "OrderReview.dll"])


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--aot", action="store_true", help="Linux x64 の Native AOT で生成と手動定義を検証")
    args = parser.parse_args()
    os.environ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    guides = {
        "README.md": EXAMPLE,
        "docs/display.md": EXAMPLE,
        "docs/formulas.md": Path("tests") / FORMULA_PROJECT,
        "docs/selection.md": EXAMPLE,
        "docs/tree.md": TREE,
        "docs/views.md": COMPOSITION,
        "docs/keys.md": Path("tests/StructuralView.ViewKeys"),
    }
    for document, folder in guides.items():
        example = (ROOT / folder / "Program.cs").read_text(encoding="utf-8")
        text = (ROOT / document).read_text(encoding="utf-8")
        if folder == TREE and (ROOT / TREE / "order.txt").read_text(encoding="utf-8") not in text:
            raise RuntimeError("ツリーの出力例とテストデータが一致しません。")
        for code in re.findall(r"```csharp\n(.*?)```", text, re.S):
            if code.strip() not in example:
                raise RuntimeError(f"{document} のコードと注文例が一致しません。")
    if (ROOT / EXAMPLE / "order.md").read_text(encoding="utf-8") not in (ROOT / "README.md").read_text(encoding="utf-8"):
        raise RuntimeError("README の変更表が注文例と一致しません。")
    if set(PROJECTS) != {p for d in ("src", "tests", "examples", "benchmarks")
                         for p in (ROOT / d).glob("*/*.csproj")}:
        raise RuntimeError("プロジェクト一覧とソリューションが一致しません。")
    run("dotnet", "build", "src/StructuralView" if args.aot else SOLUTION,
        "-c", "Release", "-warnaserror", "-m:2")
    if args.aot:
        run("dotnet", "publish", "tests/" + AOT_PROJECT, "-c", "Release", "-r", "linux-x64",
            "-warnaserror", "-m:1", "-o", "artifacts/aot")
        run(ROOT / "artifacts/aot" / AOT_PROJECT)
        run("dotnet", "publish", "tests/" + FORMULA_PROJECT, "-c", "Release", "-f", "net10.0",
            "-r", "linux-x64", "-p:VerifyFormulaAot=true", "-warnaserror", "-m:1", "-o", "artifacts/formulas-aot")
        run(ROOT / "artifacts/formulas-aot" / FORMULA_PROJECT)
    else:
        contracts()
    consume(args.aot)


if __name__ == "__main__":
    main()

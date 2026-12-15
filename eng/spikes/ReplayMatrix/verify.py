"""配布版と検証対象のパッケージを別のプロセスで使い、実際に保存した JSON を交換する。"""
from argparse import ArgumentParser
from hashlib import sha256
from itertools import product
from pathlib import Path
from shutil import copy
from subprocess import run
from tempfile import TemporaryDirectory
from zipfile import ZipFile

HERE = Path(__file__).resolve().parent
SOURCE = "c02bc6fbaba36f3613e1dfc03d48edfc51fc97e00c9e3edcc9b5ff7b3c7648d4"
RELEASES = {
    "0.1.0": "28fcd809bce119e39887f79d9dba66975fdd387782b07774603df732898443c2",
    "0.2.0": "96a6d5c433bd4abaaf5b0a4dd6de838d0f48762baecba1fa4885612547c59dae",
}


def verify(root, packages):
    feed = root / "feed"
    feed.mkdir()
    for version, expected in RELEASES.items():
        package = packages / f"Immutive.StructuralView.{version}.nupkg"
        if sha256(package.read_bytes()).hexdigest() != expected:
            raise ValueError(f"{package} の SHA-256 が配布時と異なります。")
        copy(package, feed)

    archive = root / "source.zip"
    run(["git", "archive", "--format=zip", "-o", archive, SOURCE,
         "Directory.Build.props", "global.json", "src"], cwd=HERE.parents[2], check=True)
    with ZipFile(archive) as files:
        files.extractall(root / "source")
    run(["dotnet", "pack", "src/StructuralView", "-c", "Release", "-warnaserror", "-o", feed],
        cwd=root / "source", check=True)

    # 各利用側は独立した出力先と、今回用意した 3 パッケージだけを参照する。
    copy(root / "source/global.json", root)
    (root / "NuGet.Config").write_text(
        '<configuration><packageSources><clear/><add key="local" value="feed"/></packageSources></configuration>',
        encoding="utf-8")
    builds = {}
    for version in (*RELEASES, "0.3.0-alpha.1"):
        app = root / version
        app.mkdir()
        for file in ("Reader.csproj", "Program.cs"):
            copy(HERE / file, app)
        run(["dotnet", "build", "-c", "Release", "-warnaserror", f"-p:PackageUnderTest={version}",
             f"-p:RestorePackagesPath={root / 'packages'}"], cwd=app, check=True)
        for framework in ("net10.0", "net11.0"):
            name = f"{version}-{framework}"
            reader = app / "bin/Release" / framework / "Reader.dll"
            run(["dotnet", reader, "save", name], cwd=root, check=True)
            builds[name] = reader

    for source, destination in product(builds, repeat=2):
        print(source, "→", destination, flush=True)
        run(["dotnet", builds[destination], "restore", source], cwd=root, check=True)

    def data(name):
        return {file.name: file.read_bytes() for file in (root / name).glob("*.json")}

    for name in builds:
        reference = "0.1.0-net10.0" if name.startswith("0.1.0-") else "0.2.0-net10.0"
        if data(name) != data(reference):
            raise ValueError(f"{name} と {reference} の保存結果が異なります。")
    print(f"全 {len(builds)**2} 通りの検査と同じ形式内の JSON のバイト比較に成功しました。")


if __name__ == "__main__":
    parser = ArgumentParser()
    parser.add_argument("packages", type=Path, help="v0.1.0 と v0.2.0 の配布ファイルの置き場所")
    with TemporaryDirectory() as folder:
        verify(Path(folder).resolve(), parser.parse_args().packages)

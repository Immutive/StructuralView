"""利用ガイドの Program.cs 全文をそれぞれ別のアプリとして実行する。"""
from html import escape
from pathlib import Path
import shutil
import subprocess

from verify_cases import check_types, index
from verify_matrix import TARGETS, check_targets, launch
from verify_usage import blocks, PACKAGE
from verify_docs import selection_outputs


def standalone(guide):
    """Guides with OrderReview excerpts also contain a self-contained Program.cs."""
    programs = [code for code in blocks(guide, "csharp") if code.startswith("using Immutive.StructuralView;")]
    if len(programs) != 1:
        raise RuntimeError("注文例と別に実行できる Program.cs が一つ必要です。")
    return programs[0]


def stage_resources(root, source):
    resources = Path("resources")
    shutil.copytree(source / "eng/package-resources", root / resources, ignore=shutil.ignore_patterns("bin", "obj"))
    for project in ("ShippingModels", "ResourceClient"):
        check_targets(root / resources / project / f"{project}.csproj")
    return resources / "ResourceClient"


def verify_guides(root, source, run, args, version):
    # 同じ名前の注文モデルや生成された補助型をアプリ同士で参照させない。
    guides = {
        "type-rules": ["purchase\n2\n1", "True\nTrue\nTrue\n100.00\n100.00\nModified"],
        "stable-ids": ["900"],
        "selection-parts": None,
        "bulk-pricing": ["部品と作業の同じ ID を別々に計算し、変更 3 件、変換 4 回を確認しました。"],
        "generated-shapes": ["3"],
        "filters": None,
        "overview": None,
        "selection": None,
        "collection-display": None,
        "display-defaults": None,
        "rendering": None,
        "sequences": None,
    }

    def write_project(folder, extra=""):
        (root / folder / f"{folder.name}.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFrameworks>{";".join(TARGETS)}</TargetFrameworks>
    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
    <RootNamespace>OrderExample</RootNamespace>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="{PACKAGE}" Version="{version}" />{extra}</ItemGroup>
</Project>""", encoding="utf-8")

    projects = []
    for name, expected in guides.items():
        guide = (source / "docs" / f"{name}.md").read_text(encoding="utf-8")
        if name in ("selection", "overview"):
            examples = [standalone(guide)]
        else:
            examples = blocks(guide, "csharp")
        if expected is None:
            expected = selection_outputs(guide) if name == "selection" else blocks(guide, "text")
        count = {"type-rules": 2, "rendering": 3, "sequences": 2, "filters": 2, "collection-display": 2}.get(name, 1)
        if len(examples) != count or len(expected) != count:
            raise RuntimeError(f"{name} の実行例または期待値が不足しています。")
        for i, (code, output) in enumerate(zip(examples, expected), 1):
            folder = Path("guides") / f"{name}-{i}"
            app = root / folder
            app.mkdir(parents=True)
            (app / "Program.cs").write_text(code, encoding="utf-8")
            extra = ""
            if name == "display-defaults":
                for resource in (source / "tests/DisplayContracts").glob("EstimateLabels*.resx"):
                    shutil.copyfile(resource, app / resource.name)
                extra = '<AdditionalFiles Include="EstimateLabels.resx" />'
            write_project(folder, extra)
            projects.append((folder, output))
    # The two guides must report the number of complete programs that we actually run.
    # 両言語の検証表に記す件数と、実際に実行するプログラムの件数を一致させる。
    for file, label, unit in [("verification.md", "Complete guide programs in separate apps", ""),
                              ("verification.ja.md", "ガイドのプログラム全文を別アプリで検査", " 本")]:
        total = f"{len(projects)}{unit}"
        if f"| {label} | {total} | {total} |" not in (source / "docs" / file).read_text(encoding="utf-8"):
            raise RuntimeError(f"{file} の実行例数を確認してください。検出数 {len(projects)}")
    inventory = Path("guides/public-types")
    (root / inventory).mkdir()
    (root / inventory / "Program.cs").write_text("""
using Immutive.StructuralView;
Console.WriteLine(Environment.Version);
foreach (var type in typeof(StructurePath).Assembly.GetExportedTypes())
    Console.WriteLine(type.FullName);
""", encoding="utf-8")
    write_project(inventory)
    client = stage_resources(root, source)
    apps = [folder for folder, _ in projects] + [inventory, client, client.parent / "ShippingModels"]
    entries = "".join(f'<Project Path="{folder.as_posix()}/{folder.name}.csproj" />' for folder in apps)
    (root / "Guides.slnx").write_text(f"<Solution>{entries}</Solution>", encoding="utf-8")
    run("dotnet", "build", "Guides.slnx", "-m:2", *args, cwd=root)
    cases = index(source)
    for target in TARGETS:
        def execute(folder):
            dll = root / folder / "bin/Release" / target / f"{folder.name}.dll"
            return subprocess.check_output(launch(dll, target), cwd=root, encoding="utf-8")

        run(*launch(root / client / "bin/Release" / target / "ResourceClient.dll", target), cwd=root)
        runtime, *types = execute(inventory).splitlines()
        if not runtime.startswith(target.removeprefix("net") + "."):
            raise RuntimeError(f"{target} の実行時の版が違います。{runtime}")
        check_types(source, cases, types)
        print(f"{target} 実行時 {runtime}、公開型 {len(types)} 件と利用場面を照合しました。", flush=True)
        cards = []
        for folder, expected in projects:
            result = execute(folder)
            if result.rstrip() != expected.rstrip():
                raise RuntimeError(f"{target} {folder} の出力が一致しません。{result!r}")
            program = (root / folder / "Program.cs").read_text(encoding="utf-8")
            cards.append(f'<section><h2>{escape(folder.name)}</h2><div><pre><code>{escape(program)}</code></pre>'
                         f'<pre><samp>{escape(result)}</samp></pre></div></section>')
        write_examples(source, version, runtime, cards)
        print(f"{target} 利用ガイドの実行例 {len(projects)} 件を確認しました。", flush=True)


def write_examples(source, version, runtime, cards):
    # 実行し照合したプログラムと標準出力だけをエスケープして並べる。
    directory = source / "artifacts/guides"
    directory.mkdir(exist_ok=True, parents=True)
    page = f"""<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>StructuralView examples · 検証済みの実行例</title>
<style>
body{{font:16px/1.65 system-ui,sans-serif;color:#132e38;max-width:96rem;margin:3vw auto;padding:0 3vw}}
h1,h2{{line-height:1.25}}h2{{border-top:1px solid #96adb5;padding-top:1em}}
div{{display:grid;grid-template-columns:minmax(0,2fr) minmax(0,1fr);gap:1rem}}
pre{{white-space:pre-wrap;overflow-wrap:anywhere;background:#f0f4f7;padding:1rem;margin:0}}
pre+pre{{background:#e6f6ec}}@media(max-width:55rem){{div{{grid-template-columns:1fr}}}}
</style></head><body><main><h1>Verified examples · <span lang="ja">検証済みの実行例</span></h1>
<p>Immutive.StructuralView {escape(version)} · .NET {escape(runtime)} · {len(cards)} examples</p>
<p>Each section shows Program.cs followed by its output in green.</p>
<p lang="ja">各例の Program.cs と実行結果を順に示します。緑の背景は標準出力です。</p>
{''.join(cards)}</main></body></html>"""
    (directory / f"{runtime}.html").write_text(page, encoding="utf-8")

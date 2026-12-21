"""配布パッケージと各導入手順から、それぞれ空の場所に利用アプリを作る。"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import re
import shlex
import shutil
import subprocess
import tempfile
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from schema_sample import blocks, compose
from verify_docs import check_pair
from verify_matrix import TARGETS, check_runtime

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = "Immutive.StructuralView"
GUIDE = "docs/package-usage.md"
QUICK = "docs/quick-start.md"
FIRST_SCHEMA = "docs/first-schema.md"
NUGET_ORG = "https://api.nuget.org/v3/index.json"
SKILL = "skills/structuralview/SKILL.md"
ONLINE_GUIDES = {"": "https://immutive.github.io/StructuralView/docs/",
                 ".ja": "https://immutive.github.io/StructuralView/ja/docs/"}


def readme_paths(readme, prefix, source, online):
    # パッケージでは [説明](絶対 URL) のみを使う。参照形式や HTML が検査をすり抜けないようにする。
    inline = re.compile(r"\]\(([^)\r\n]*)\)")
    if re.search(r"\][(:]|\b(?:href|src)\s*=|://", inline.sub("", readme), re.I):
        raise RuntimeError("パッケージの README ではインライン形式のリンクを使ってください。")
    for url in inline.findall(readme):
        if url in online.values():
            continue
        path = url.removeprefix(prefix)
        if (not url.startswith(prefix) or not re.fullmatch(r"[\w-]+(?:[./][\w-]+)*", path)
                or not (source / path).is_file() or not (source / path).resolve().is_relative_to(source.resolve())):
            raise RuntimeError(f"README のリンクが同じ版の資料を指していません。{url}")
        yield path


def check_languages(readme, prefix, suffix, guides, online):
    sections = re.split(r"^## ", readme, flags=re.M)
    if [part.partition("\n")[0].strip() for part in sections[1:3]] != ["English", "日本語"]:
        raise RuntimeError("README の言語別の見出しを確認してください。")
    en, ja = ("", ".ja") if suffix == ".ja" else (".en", "")
    for label, section, locale in (("English guides", sections[1], en), ("日本語ガイド", sections[2], ja)):
        index = f"[{label}]({prefix}docs/README{locale}.md)"
        paths = set(re.findall(re.escape(prefix) + r"((?:docs|skills)/[^)]+)\)", section))
        expected = {path.replace(".md", locale + ".md").replace(".svg", locale + ".svg") for path in guides}
        # Pages へのリンクだけは最新の開発版。各言語の節から対応する一覧に一度だけ案内する。
        if online:
            link = f"]({online[locale]})"
            if readme.count(link) != 1 or link not in section:
                raise RuntimeError(f"オンラインガイドのリンク数または言語が一致しません。{label}")
        if index not in sections[0] or paths != expected:
            raise RuntimeError(f"README のリンクの言語が一致しません。{label}")


def check_links(package, source):
    with ZipFile(package) as archive:
        metadata = ET.fromstring(archive.read(PACKAGE + ".nuspec"))
        version = metadata.findtext(".//{*}version")
        commit = metadata.find(".//{*}repository").get("commit", "")
        readme = archive.read(metadata.findtext(".//{*}readme")).decode("utf-8-sig")
    if not re.fullmatch(r"[0-9a-f]{40}|[0-9a-f]{64}", commit) or readme.splitlines()[0] != f"# {PACKAGE} {version}":
        raise RuntimeError("README の版とパッケージのコミットを確認してください。")
    if (source / ".git").exists():
        head = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=source, text=True).strip()
        if head != commit:
            raise RuntimeError("配布物と照合する資料のコミットが一致しません。")
    prefix = f"https://github.com/Immutive/StructuralView/blob/{commit}/"
    expected = {GUIDE, SKILL, "docs/views.md", "docs/order-view.svg", "docs/restart.md",
                "docs/upgrade-0.2.md", "examples/OrderReview/order.md", "examples/OrderReview/order.html"}
    if (source / QUICK).is_file():
        expected.add(QUICK)
    if (source / "src/StructuralView/StructuralView.csproj").is_file() and ET.parse(
            source / "src/StructuralView/StructuralView.csproj").findtext(".//AssemblyName") == PACKAGE:
        expected.add("docs/compatibility.md")
    # 過去のタグの再検査では、その版の配布物にあった資料だけを必須とする。
    suffix = ".ja" if source == ROOT or (source / "docs/package-usage.ja.md").exists() else ""
    if not suffix and (source / "docs/package-usage.en.md").exists():
        suffix = ".en"
    if suffix:
        for path in (GUIDE, SKILL):
            check_pair(source / path, suffix)
        expected.update({"LICENSE", "examples/OrderReview/Program.cs"})
    # Pages の概要ガイドを導入する前の版では、同じコミットのファイルへのリンクだけを許可する。
    online = ONLINE_GUIDES if source == ROOT or (source / "docs/overview.md").is_file() else {}
    paths = set(readme_paths(readme, prefix, source, online))
    if suffix:
        guides = {path for path in expected if path.startswith(("docs/", "skills/"))}
        check_languages(readme, prefix, suffix, guides, online)
    expected -= paths
    if expected:
        raise RuntimeError(f"パッケージからたどれない資料があります。{sorted(expected)}")

    # 図で使う選択と値が導入例に対応することを確認する。
    for locale in ("", suffix) if suffix else ("",):
        drawing = ET.parse(source / f"docs/order-view{locale}.svg")
        labels = {text.text for text in drawing.findall(".//{*}text")}
        if not {"Order.StructureSchema", ".Lines.ByKey(7)", ".UnitPrice", "50", "100 → 50"} <= labels:
            raise RuntimeError(f"注文の図と明細 7 の比較例が一致しません。order-view{locale}.svg")
    return version


def sdks():
    installed = subprocess.check_output(["dotnet", "--list-sdks"], text=True)
    for major in (10, 11):
        patches = re.findall(rf"^{major}\.0\.(\d+)\s", installed, re.MULTILINE)
        if not patches:
            raise RuntimeError(f"安定版の .NET {major} SDK が必要です。")
        yield f"{major}.0.{max(map(int, patches))}"


def check_restore(root, project, version, package, *, online=False):
    assets = json.loads((root / project / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    sources = set(assets["project"]["restore"]["sources"])
    expected = {NUGET_ORG} if online else {root / "packages"}
    if not online:
        sources = {Path(path).resolve() for path in sources}
    folders = {Path(path).resolve() for path in assets["packageFolders"]}
    packages = {key for key, item in assets["libraries"].items() if item["type"] == "package"}
    if (sources != expected or folders != {root / "cache"} or
            packages != {f"{PACKAGE}/{version}"}):
        raise RuntimeError(f"{project} で指定外のソース、キャッシュ、依存関係を検出しました。")
    restored = root / "cache" / PACKAGE.lower() / version / package.name.lower()
    if restored.read_bytes() != package.read_bytes():
        raise RuntimeError(f"{project} の復元結果が配布物と異なります。")


def installation_commands(script, *, online):
    # Older tags use a local folder. Always inspect the documented source before selecting the test feed.
    sources = re.findall(r"(?<!\S)--source (\S+)", script)
    if script.count("--source") != 1 or sources not in (["./packages"], [NUGET_ORG]):
        raise RuntimeError("導入手順のパッケージ取得元を確認してください。")
    return script.replace("--source " + sources[0], "--source " + (NUGET_ORG if online else "./packages"))


def try_schemas(source, app, run):
    # Reuse the quick start's restored project, with a fresh Program.cs for each complete example.
    check_pair(source / FIRST_SCHEMA)
    guide = (source / FIRST_SCHEMA).read_text(encoding="utf-8")
    programs, outputs = blocks(guide, "csharp"), blocks(guide, "text")
    if len(programs) != 3 or len(outputs) != 3:
        raise RuntimeError(f"{FIRST_SCHEMA} には宣言・動的定義・拡張の 3 組が必要です。")
    for index, (code, expected) in enumerate(zip(programs, outputs)):
        (app / "Program.cs").write_text(code, encoding="utf-8")
        command = ["run", "--project", app.name, "-c", "Release", "--no-restore"]
        actual = run(*command)
        if actual != expected:
            raise RuntimeError(f"{FIRST_SCHEMA} の例 {index + 1} の出力が異なります。\n{actual}")
        if index == 1 and run(*command, "--no-build", "--", "--price-only") != "UnitPrice = 50\n":
            raise RuntimeError("動的定義の --price-only で単価だけを取得できません。")
    print(f"{FIRST_SCHEMA}  スキーマの定義 3 通りと --price-only を確認しました。", flush=True)


def try_sources(source, app, main, expected, run):
    guide = source / "docs/schema-sources.md"
    if not guide.exists() and source != ROOT:  # Older release tags predate the comparison guide.
        return
    check_pair(guide)
    sample = compose(main, guide.read_text(encoding="utf-8"))
    program = app / "Program.cs"
    program.write_text(sample.program, encoding="utf-8")
    command = ["run", "--project", app.name, "-c", "Release", "--no-restore"]
    run("build", app.name, "-c", "Release", "--no-restore")
    for name in sample.choices:
        for args, result in [([], expected), (["--web"], sample.focused_output)]:
            actual = run(*command, "--no-build", "--", name, *args)
            if actual != result:
                raise RuntimeError(f"{guide} の {name} {args} の出力が異なります。\n{actual}")

    # Also check properties that are invisible in the two rendered snapshots.
    shutil.copyfile(ROOT / "eng/SchemaSampleChecks.cs", app / "SchemaSampleChecks.cs")
    verify = (sample.shortcut + "SchemaSampleChecks.Verify([" + ", ".join(sample.choices.values())
              + "], selected, before, after);")
    program.write_text(sample.program.replace(sample.selected, verify), encoding="utf-8")
    if run(*command, "--", "attributes") != expected:
        raise RuntimeError("定義と復元の検証後に出力が変わりました。")
    print("SchemaSources  3 方式 × 全体と 1 項目、日英の表示、定義・取得・照合・相互復元を確認しました。", flush=True)


def try_guide(package, source, version, sdk, document, *, online=False):
    guide = (source / document).read_text(encoding="utf-8")
    examples = blocks(guide, "csharp")
    choice = None
    if document == QUICK and "StructureDisplayResource(" in guide:
        main, choice = examples
        examples = [main]
    paths = {GUIDE: ["OrderGuide/Program.cs"], QUICK: ["FirstView/Program.cs"],
             SKILL: ["Models/Class1.cs", "Review/Program.cs"]}[document]
    commands = blocks(guide, "sh")
    if len(examples) != len(paths) or len(commands) != (3 if document == GUIDE else 2):
        raise RuntimeError(f"{document} の手順またはサンプル数を確認してください。")

    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder).resolve()
        home = root / "home"
        home.mkdir()
        commands[0] = installation_commands(commands[0], online=online)
        if not online:
            (root / "packages").mkdir()
            shutil.copyfile(package, root / "packages" / package.name)
        # Visual Studio などが追加したコンピューター共通のフォルダーも使用しない。
        (root / "NuGet.Config").write_text(
            "<configuration><packageSources><clear /></packageSources>"
            "<fallbackPackageFolders><clear /></fallbackPackageFolders></configuration>", encoding="utf-8")
        (root / "global.json").write_text(json.dumps({"sdk": {"version": sdk, "rollForward": "disable"}}),
                                          encoding="utf-8")
        # SDK 本体のみ共有する。ホーム、復元先、NuGet のキャッシュは実行ごとに分ける。
        env = dict(os.environ, HOME=str(home), USERPROFILE=str(home), DOTNET_CLI_HOME=str(home),
                   APPDATA=str(home), XDG_CONFIG_HOME=str(home), LOCALAPPDATA=str(home),
                   NUGET_PACKAGES=str(root / "cache"), NUGET_HTTP_CACHE_PATH=str(root / "http"),
                   NUGET_PLUGINS_CACHE_PATH=str(root / "plugins"), NUGET_SCRATCH=str(root / "scratch"),
                   DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_ROLL_FORWARD="LatestPatch",
                   DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1", DOTNET_GENERATE_ASPNET_CERTIFICATE="false",
                   DOTNET_CLI_USE_MSBUILD_SERVER="0", MSBUILDDISABLENODEREUSE="1", UseSharedCompilation="false",
                   # SDK のワークロードが暗黙に追加するローカルの復元元も無効化する。
                   DisableImplicitLibraryPacksFolder="true", DisableImplicitNuGetFallbackFolder="true",
                   RestoreConfigFile=str(root / "NuGet.Config"), TreatWarningsAsErrors="true")

        def dotnet(*args):
            result = subprocess.run(["dotnet", *args], cwd=root, env=env, stdout=subprocess.PIPE,
                                    text=True, encoding="utf-8", errors="replace")
            if result.returncode:
                print(result.stdout)
                result.check_returncode()
            return result.stdout

        def execute(line):
            tool, *args = shlex.split(line)
            if tool != "dotnet":
                raise RuntimeError(f"{document} の dotnet コマンドを確認してください。")
            return dotnet(*args)

        if dotnet("--version").strip() != sdk:
            raise RuntimeError(f".NET SDK {sdk} が選択されませんでした。")
        for command in commands[0].splitlines():
            execute(command)
        for path, code in zip(paths, examples):
            check_restore(root, Path(path).parent, version, package, online=online)
            (root / path).write_text(code, encoding="utf-8")
        if document == QUICK and "StructureDisplayResource(" in examples[0]:
            neutral, japanese = blocks(guide, "xml")
            (root / "FirstView/Labels.resx").write_text(neutral, encoding="utf-8")
            (root / "FirstView/Labels.ja.resx").write_text(japanese, encoding="utf-8")

        expected, = blocks(guide, "markdown" if document == GUIDE else "text")
        for step, command in enumerate(commands[1:]):
            if step == 1:
                # 移行例だけに、すでに保存してある二つの JSON を渡す。
                for name in ["order-definition.json", "order-selection.json"]:
                    shutil.copyfile(source / "tests/SelectionContracts/Fixtures" / name, root / name)
                (root / "order.html").unlink()
            output = execute(command.strip())
            if output != expected:
                raise RuntimeError(f"{document} の記載と標準出力が一致しません。\n{output}")
            if document == GUIDE:
                html, = blocks(guide, "html")
                actual = (root / "order.html").read_text(encoding="utf-8")
                if actual != html:
                    raise RuntimeError(f"{document} の記載と HTML が一致しません。\n{actual}")
        app = Path(paths[-1]).parent
        target = "net" + sdk.rsplit(".", 1)[0]
        check_runtime(root / app / "bin/Release" / target / f"{app.name}.dll", target)
        print(f"{PACKAGE} {version} / SDK {sdk} / {target} / {document}  掲載した実行結果と照合しました。", flush=True)
        if document == QUICK and (source / FIRST_SCHEMA).is_file():
            if choice is not None:
                original = "var diff = App.StructureSchema.Compare(before, after);\n"
                if examples[0].count(original) != 1 or ".Select(" in examples[0]:
                    raise RuntimeError("入門では項目を絞らずにスキーマ全体を一度だけ比較してください。")
                (root / app / "Program.cs").write_text(examples[0].replace(original, choice), encoding="utf-8")
                chosen = execute(commands[1].strip()).strip().split("\n\n")
                full = expected.strip().split("\n\n")
                if (len(chosen) != 4 or chosen[1::2] != full[1::2] or
                        any("web" not in text or "443" not in text or "db" in text for text in chosen[::2])):
                    raise RuntimeError("型付きの指定後は web のポートを表示し、比較結果は維持してください。")
            try_schemas(source, root / app, dotnet)
            if choice is not None:
                try_sources(source, root / app, examples[0], expected, dotnet)


def _check_examples(package, source, version, versions, guides, parallel=True):
    def check_sdk(sdk):
        for guide in guides:
            try_guide(package, source, version, sdk, guide)

    # Only Verify may overlap the two SDKs. Each try_guide owns its home, cache and feed.
    # 同じ SDK 内の手順は順番を保つ。全件の結果を取得し、片方の失敗も呼び出し元へ戻す。
    if parallel and source == ROOT and os.environ.get("GITHUB_WORKFLOW") == "Verify":
        with ThreadPoolExecutor(max_workers=2) as pool:
            list(pool.map(check_sdk, versions))
    else:
        for sdk in versions:
            check_sdk(sdk)


def verify_quick_start(package, version, source=ROOT, parallel=True):
    check_pair(source / QUICK)
    filename = f"{PACKAGE}.{version}.nupkg"
    url = f"https://github.com/Immutive/StructuralView/releases/download/v{version}/{filename}"
    for file in (source / QUICK, (source / QUICK).with_suffix(".ja.md")):
        if f"]({url})" not in file.read_text(encoding="utf-8"):
            raise RuntimeError(f"{file} の配布版へのリンクを確認してください。")
    _check_examples(package, source, version, sdks(), (QUICK,), parallel)


def verify_usage(package, source=ROOT):
    import hashlib
    import time
    if source != ROOT or os.environ.get("GITHUB_WORKFLOW") != "Verify":
        return _once(package, source, True)
    digest = hashlib.sha256(package.read_bytes()).hexdigest()
    order = "ABBA" if os.name == "nt" else "BAAB"
    for i, mode in enumerate(order, 1):
        start = time.monotonic()
        _once(package, source, mode == "B")
        duration = time.monotonic() - start
        if hashlib.sha256(package.read_bytes()).hexdigest() != digest:
            raise RuntimeError("配布候補の不一致")
        print(f"CYCLE14 {i} {mode} {duration:.3f} {digest}", flush=True)


def _once(package, source, parallel):
    version = check_links(package, source)
    versions = list(sdks())
    if tuple("net" + v.rsplit(".", 1)[0] for v in versions) != TARGETS:
        raise RuntimeError(f"導入例をビルドする SDK を確認してください。{versions}")
    if "-" not in version and (source / QUICK).is_file():
        verify_quick_start(package, version, source, parallel)
    _check_examples(package, source, version, versions, (GUIDE, SKILL), parallel)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path)
    verify_usage(parser.parse_args().package.resolve())

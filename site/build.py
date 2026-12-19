"""Build artifacts/pages from checked-in guides and compiled C# examples."""
import json
from pathlib import Path
import shutil
import subprocess
import sys
from xml.etree import ElementTree

import verify_examples as verify
import localized
import schema_sources
from api_index import member_index, playground_index
from catalog import entries, link_examples, link_workflows, workflows
from check_links import check
from content import pair_sections, render, sources
from decisions import illustrate
from layout import Page
from navigation import check_guides, guides
from search import search_index
from tour import illustrate_concepts

SITE = Path(__file__).resolve().parent
ROOT = SITE.parent
OUTPUT = ROOT / "artifacts"
PUBLIC = OUTPUT / "pages"
PUBLISH = OUTPUT / "playground"
SAMPLE = OUTPUT / "sample.json"


def run(*args):
    subprocess.run(args, check=True, cwd=ROOT)


def clean(path):
    if path.exists():
        shutil.rmtree(path)


def compile_examples():
    for framework in ("net10.0", "net11.0"):
        run("dotnet", "run", "--project", "site/Playground.Tests", "-c", "Release", "-f", framework)
    verify.build()
    run("dotnet", "run", "--project", "site/OrderSample", "-c", "Release", "--", str(SAMPLE))
    run(sys.executable, "eng/ApiUsage/check.py")
    run("dotnet", "run", "--project", "eng/ApiUsage", "-c", "Release")
    clean(PUBLISH)
    run("dotnet", "publish", "site/Playground", "-c", "Release", "--output", str(PUBLISH), "-warnaserror")


def write(path, html):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(html, encoding="utf-8")


def generate():
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    version = ElementTree.parse(ROOT / "Directory.Build.props").findtext("PropertyGroup/Version")
    sample = json.loads(SAMPLE.read_text(encoding="utf-8"))
    app = PUBLISH / "wwwroot"
    shell = (app / "index.html").read_text(encoding="utf-8")
    clean(PUBLIC)
    shutil.copytree(app / "_framework", PUBLIC / "_framework")
    shutil.copytree(SITE / "assets", PUBLIC / "assets")
    # Keep the same module URL as a hosted Razor class library on both language routes.
    # 日英いずれも Razor クラスライブラリと同じ URL でレポート部品を読み込む。
    module = Path("_content/Immutive.StructuralView.Blazor/report.js")
    (PUBLIC / module).parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(app / module, PUBLIC / module)
    with (PUBLIC / "assets/site.css").open("a", encoding="utf-8") as css:
        css.write((ROOT / "src/StructuralView.Blazor/wwwroot/editor.css").read_text(encoding="utf-8"))
    media = PUBLIC / "assets/media"
    media.mkdir(exist_ok=True)
    for image in (ROOT / "docs").glob("*.svg"):
        shutil.copy2(image, media)
    (PUBLIC / ".nojekyll").touch()

    matrix = verify.results()
    verify.verify_results(matrix, verify.read(SITE / "expected.json"))
    members, hits = verify.read(verify.REPORT / "members.json"), verify.coverage()
    routes = sources(ROOT)
    source_of = {route: source for source, route in routes.items()}
    starter = localized.files((ROOT / source_of["docs/quick-start/"]).read_text(encoding="utf-8"))
    localized.archive(PUBLIC / "assets/FirstView.zip", starter[0])
    sample_guide = ROOT / source_of["docs/schema-sources/"]
    variants = schema_sources.compose(starter[0]["Program.cs"], sample_guide.read_text(encoding="utf-8"))
    localized.archive(PUBLIC / "assets/SchemaSources.zip", {**starter[0], "Program.cs": variants.program})
    check_guides(ROOT)
    articles = {route: render(ROOT, path, routes, revision) for path, route in routes.items()
                if route.startswith(("docs/", "ja/docs/"))}
    for route, _, _ in guides(False):
        pair_sections(articles[route], articles["ja/" + route])
    built = set()
    for ja in (False, True):
        home = Page(ja, "", revision, version)
        playground = Page(ja, "playground/", revision, version)
        outputs = matrix["ja-JP" if ja else "en-US"]
        intro = (ROOT / source_of[home.path + "docs/first-schema/"]).read_text(encoding="utf-8")
        write(PUBLIC / home.path / "index.html", home.home(sample, outputs, intro, localized.preview(*starter, home)))
        write(PUBLIC / playground.path / "index.html", playground.app(shell, outputs))
        examples = entries(ROOT, revision, ja)
        write(PUBLIC / home.path / "examples.json", json.dumps(examples, ensure_ascii=False))
        tasks = workflows(ROOT, revision, ja, {k: v for k, v in outputs.items() if not k.isdigit()})
        pages = verify.published(examples, tasks, revision, outputs)
        signatures = verify.verify_api(members, hits, pages)
        print(f"Verified {home.lang}: {len(signatures)} public declarations in {len(pages)} Playground examples.")
        write(PUBLIC / home.path / "workflows.json", json.dumps(tasks, ensure_ascii=False))
        index = []
        for route, label, category in guides(ja):
            page = Page(ja, route, revision, version)
            source = source_of[page.path]
            article = articles[page.path]
            illustrate(route, article, outputs, ja)
            if route == "docs/concepts/":
                illustrate_concepts(article, sample["tour"][page.lang], page.t)
            if route == "docs/schema-sources/":
                schema_sources.illustrate(article, variants, starter[1], page)
            link_examples(article, route, page.local, ja, len(examples))
            if route == "docs/workflows/":
                link_workflows(article, page.local, ja, tasks)
            if route == "docs/public-types/":
                article["html"] = (playground_index(ROOT, revision, page.local, ja, signatures)
                                   + member_index(ROOT, revision, page.local, ja, len(examples)) + article["html"])
            write(PUBLIC / page.path / "index.html", page.guide(source, article))
            index.append([route, label, category, article["title"], article["sections"]])
            built.add(page.path)
        search = search_index(index, examples, tasks, signatures)
        write(PUBLIC / home.path / "search.json", json.dumps(search, ensure_ascii=False, separators=(",", ":")))
    if built != set(source_of):
        raise ValueError(f"Guide navigation mismatch: {built ^ set(source_of)}")
    check(PUBLIC)
    print(f"Verified {len(built)} guides, two home pages and two Playgrounds at {revision[:8]}.")


if __name__ == "__main__":
    OUTPUT.mkdir(exist_ok=True)
    run(sys.executable, "-m", "unittest", "discover", "-s", "site")
    compile_examples()
    generate()

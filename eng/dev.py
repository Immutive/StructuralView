"""StructuralView の開発コマンド。検査は公開、承認、ステージ操作を行わない。"""
import argparse
from pathlib import Path
import subprocess
import sys
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def resume():
    # 原則と開発版の正本を読む。ネットワークに接続せず、公開状況は推測しない。
    design = (ROOT / "docs/design.ja.md").read_text(encoding="utf-8")
    version = ET.parse(ROOT / "Directory.Build.props").findtext("PropertyGroup/Version")
    print(f"作業ツリーの版 {version}　開始・再開の手順は AGENTS.md")
    print("\n\n".join(design.split("\n\n")[2:4]), flush=True)
    for args in (("status", "-sb"), ("log", "-1", "--oneline"), ("diff", "--stat", "HEAD")):
        subprocess.run(["git", *args], cwd=ROOT, check=True)
    print("docs/design.ja.md ・ docs/use-cases.ja.md ・ docs/compatibility.ja.md")
    print("Pages の目的・構成・目次の方針は site/EDITORIAL.ja.md")
    print("配布版・未統合の変更・保留事項は関連する Issue と PR を照合してください。")
    print("https://github.com/Immutive/StructuralView/issues/16")


def run(script, *args):
    print("$", sys.executable, script, *args, flush=True)
    subprocess.run([sys.executable, script, *args], cwd=ROOT, check=True)


def parser():
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    verbs = cli.add_subparsers(dest="verb", required=True)
    verbs.add_parser("resume", help="作業ツリーの状態と設計の参照先を確認")
    context = verbs.add_parser("context", help="変更に関係する根拠をトークン上限内で抽出する")
    context.add_argument("--change", required=True)
    context.add_argument("--budget", type=int, default=1024)
    trace = verbs.add_parser("trace", help="spike の開発要件と検証先を照合（読み取り専用）")
    modes = trace.add_mutually_exclusive_group()
    modes.add_argument("--case", type=int, help="利用例から要件と根拠を取得")
    modes.add_argument("--base", help="Git 基準版からの影響候補を抽出")
    modes.add_argument("--view", action="store_true", help="Markdown を標準出力へ出力")
    commit = verbs.add_parser("commit", help="前後の名義を照合し、ステージ済みの差分をコミット")
    commit.add_argument("-m", "--message", required=True)
    check = verbs.add_parser("check", help="目的ごとの検証を選択")
    tests = check.add_subparsers(dest="target", required=True)
    tests.add_parser("quick", help="ビルド前の整合性、日英の原稿と開発ツールを検査")
    contracts = tests.add_parser("contracts", help="軽量検査、実行例、ライブラリ、パッケージを検査")
    contracts.add_argument("--aot", action="store_true", help="Linux x64 で Native AOT の経路を選択")
    tests.add_parser("identity", help="Git の実効名義をローカルの設定と照合")
    pr = tests.add_parser("pr", help="現在の HEAD と PR、main、最新の Verify の状態を照合")
    pr.add_argument("number", type=int)
    release = tests.add_parser("release", help="ダウンロードした配布物の SHA-256、タグ、Release ビルドと文書を照合")
    release.add_argument("package", type=Path, help="GitHub Releases から取得した nupkg")
    release.add_argument("--sha256", required=True, help="配布ワークフローが記録した SHA-256")
    nuget = tests.add_parser("nuget", help="GitHub の公開パッケージを取得して照合。投稿は行わない")
    nuget.add_argument("version", help="先頭の v を除いた正式版の版番号")
    nuget.add_argument("--sha256", required=True, help="配布ワークフローが記録した SHA-256")
    nuget.add_argument("--published", action="store_true", help="NuGet.org の署名、内容と両 SDK での導入も確認")
    bookmarks = tests.add_parser("bookmarks", help="以前のガイド URL と見出しを照合")
    site = tests.add_parser("site", help="旧リンクの検査、公開用ビルド、ブラウザー検査を順に実行")
    browser = tests.add_parser("browser", help="ビルド済みのサイトを Chromium で再検査")
    for cmd in (bookmarks, site):
        cmd.add_argument("--base", default="origin/main", help="旧リンクの比較元（既定はローカルの origin/main）")
    for cmd in (site, browser):
        cmd.add_argument("--full", action="store_true", help="全入力、検索先、画面幅を追加検査")
    tests.add_parser("published", help="公開済み Pages が HEAD と一致することと動作を検査")
    return cli


def execute(args):
    if args.verb == "resume":
        return resume()
    if args.verb == "context":
        subprocess.run([sys.executable, ROOT / "spikes/trace/v5/extract.py",
                        "--change", args.change, "--budget", str(args.budget)],
                       cwd=ROOT, check=True)
        return
    if args.verb == "trace":
        flags = []
        if args.case is not None:
            flags = ["--case", str(args.case)]
        elif args.base:
            flags = ["--base", args.base]
        elif args.view:
            flags = ["--view"]
        subprocess.run([sys.executable, ROOT / "spikes/trace/v2/trace_v2.py", *flags],
                       cwd=ROOT, check=True)
        return
    if args.verb == "commit":
        from agent_commit import commit
        print("名義照合済み", commit(ROOT, args.message))
        return
    target = args.target
    if target == "identity":
        from agent_commit import check_identity
        check_identity(ROOT)
        print("Git の author と committer は指定した名義と一致します。")
    elif target == "pr":
        from verify_pr import check_pr
        check_pr(ROOT, args.number)
    elif target == "release":
        from verify_distribution import verify_release
        verify_release(args.package.resolve(), ROOT, args.sha256)
    elif target == "nuget":
        from verify_nuget import check_nuget
        check_nuget(ROOT, args.version, args.sha256, args.published)
    elif target == "quick":
        from verify import preflight
        preflight()
    elif target == "contracts":
        run("eng/verify.py", *(["--aot"] if args.aot else []))
    elif target == "published":
        run("site/smoke.py", "--published")
    elif target in ("bookmarks", "site", "browser"):
        if target != "browser":
            run("site/bookmarks.py", "--base", args.base)
        if target == "site":
            run("site/build.py")
        if target != "bookmarks":
            run("site/smoke.py", *(["--full"] if args.full else []))
    else:
        raise ValueError(f"Unknown check {target}")


def main(argv=None):
    cli = parser()
    args = cli.parse_args(argv)
    try:
        execute(args)
    except subprocess.CalledProcessError as error:
        cli.exit(1, f"検査に失敗しました（終了コード {error.returncode}）。\n")
    except (OSError, RuntimeError, ValueError) as error:
        cli.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()

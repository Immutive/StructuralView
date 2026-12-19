"""Markdown のリポジトリ内リンク、見出し、README からガイドへの経路を検査する。"""
import re
import subprocess
from urllib.parse import unquote


# 以前案内した英語版の入口。新しいガイド一覧には含めない。
BOOKMARKS = {"README.en.md", "docs/README.en.md"}


def anchors(text):
    # このリポジトリで使う ATX 見出しと重複する見出しを扱う。
    names = set()
    for heading in re.findall(r"^#{1,6} (.+)$", text, re.M):
        title = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", heading.strip())
        slug = re.sub(r"[^\w -]", "", title.lower()).replace(" ", "-")
        name = slug
        number = 0
        while name in names:
            number += 1
            name = f"{slug}-{number}"
        names.add(name)
    return names | set(re.findall(r'<a (?:id|name)="([^"]+)"', text))


def check_navigation(root, documents):
    pages = {p: re.sub(r"^```.*?^```[ \t]*$", "", p.read_text(encoding="utf-8"), flags=re.M | re.S)
             for p in documents}
    sections = {p: anchors(text) for p, text in pages.items()}
    links = {p: set() for p in pages}
    errors = []
    for page, text in pages.items():
        for url in re.findall(r"\]\(([^)\s]+)\)", text):
            file, _, anchor = url.partition("#")
            if ":" in file or file.startswith("/"):
                continue
            target = (page.parent / unquote(file)).resolve() if file else page
            if target in pages:
                links[page].add(target)
            if (not target.is_relative_to(root) or not target.exists() or
                    (target in sections and anchor and unquote(anchor) not in sections[target])):
                errors.append(f"{page.relative_to(root)} → {url}")
    # 翻訳リンクを経由すれば読める、という状態も検出する。
    for homepage in ("README.md", "README.ja.md"):
        if homepage == "README.ja.md" and root / homepage not in pages:
            continue
        def same_language(page):
            return page.name.endswith(".ja.md") == homepage.endswith(".ja.md")

        pending = [root / homepage]
        seen = set()
        while pending:
            page = pending.pop()
            if page not in seen:
                seen.add(page)
                pending.extend(target for target in links[page] if same_language(target))
        for page in sorted(pages.keys() - seen):
            if page.relative_to(root).as_posix() in BOOKMARKS:
                continue
            if same_language(page) and page.is_relative_to(root / "docs"):
                errors.append(f"{homepage} から到達できません。{page.relative_to(root)}")
    if errors:
        raise RuntimeError("\n".join(errors))


def selection_outputs(text):
    """Skip the localized tree diagram and compare the executable picker output."""
    return re.findall(r"^```text\n(.*?)^```[ \t]*$", text, re.M | re.S)[1:]


def check_pair(page, suffix=".ja"):
    # 過去のパッケージを検証するときは日本語が標準で英語が .en.md。
    other = page.with_suffix(suffix + ".md")
    japanese = other if suffix == ".ja" else page

    def content(source, counterpart):
        if not source.is_file():
            raise RuntimeError(f"対訳がありません。{source}")
        text = source.read_text(encoding="utf-8")
        prose = re.sub(r"^```.*?^```[ \t]*$", "", text, flags=re.M | re.S)
        label = "English" if source == japanese else "日本語"
        switch = f"[{label}]({counterpart.name})"
        if switch not in prose:
            raise RuntimeError(f"対訳へのリンクがありません。{source} → {switch}")
        # text は出力例に加え、言語別の説明図にも使う。実行検査の期待値は同一に保つ。
        output = page.name in {"schema-sources.md", "first-schema.md", "quick-start.md", "sequences.md", "rendering.md", "selection-parts.md",
                               "display-defaults.md", "filters.md", "collection-display.md", "overview.md", "SKILL.md"}
        paths = {path for path in re.findall(r"\]\(([^)#\s]+)", prose)
                 if ":" not in path and path != counterpart.name}
        targets = set()
        for path in paths:
            base = path.replace(suffix + ".md", ".md").replace(suffix + ".svg", ".svg").replace(suffix + ".gif", ".gif")
            targets.add(base)
            if base.endswith((".md", ".svg", ".gif")):
                name, ext = base.rsplit(".", 1)
                alternate = f"{name}{suffix}.{ext}"
                # 両言語の一覧を案内する場合も、読んでいる言語のリンクを必須にする。
                expected = base if source == page else alternate
                if expected not in paths and (source.parent / expected).is_file():
                    raise RuntimeError(f"同じ言語へのリンクがありません。{source} → {expected}")
        blocks = [(language, code) for language, code in
                  re.findall(r"^```([^\n]*)\n(.*?)^```[ \t]*$", text, re.M | re.S)
                  if language != "text" or output]
        if page.name == "selection.md":
            # Only the first text block is a diagram translated for the reader.
            blocks.extend(("output", s) for s in selection_outputs(text))
        return targets, blocks

    targets, blocks = content(page, other)
    translated, examples = content(other, page)
    if targets != translated:
        raise RuntimeError(f"日英のガイドや実行例の参照先が異なります。{page} {sorted(targets ^ translated)}")
    if blocks != examples:
        raise RuntimeError(f"日英の実行例、コマンドまたは期待値が異なります。{page} / {other}")

    if page.name == "public-types.md":
        phases = {"定義": "Definition", "選択": "Selection", "評価": "Evaluation",
                  "比較": "Comparison", "表示": "Display", "出力": "Output"}

        def rows(source):
            for line in source.read_text(encoding="utf-8").splitlines():
                if line.startswith("| ") and "`" in line:
                    phase, ids, names = map(str.strip, line.strip("|").split("|"))
                    if source == japanese:
                        phase = phases.get(phase, "")
                    yield phase, ids.replace("・", ", "), names.replace("、", ", ")

        if list(rows(page)) != list(rows(other)):
            raise RuntimeError("日英の公開型、操作または利用場面の対応が異なります。")


def check_translations(root, documents):
    guides = {root / path for path in ("README.md", "src/StructuralView.Generator/README.md",
              "site/README.md", "site/EDITORIAL.md", "site/READERS.md", "eng/README.md", "eng/first-use/task.md", "skills/structuralview/SKILL.md", "benchmarks/README.md",
              "benchmarks/price-sharing.md", "benchmarks/Competitors/README.md")}
    for page in documents:
        if page.relative_to(root).as_posix() in BOOKMARKS:
            text = page.read_text(encoding="utf-8")
            if "[English](README.md)" not in text or "[日本語](README.ja.md)" not in text:
                raise RuntimeError(f"移動先の案内がありません。{page}")
        elif page.is_relative_to(root / "docs"):
            guides.add(page.with_name(page.name.replace(".ja.md", ".md")))
    for page in sorted(guides):
        check_pair(page)
    print(f"日英 {len(guides)} 組の対訳リンクと実行例を確認しました。", flush=True)


def verify_docs(root):
    files = subprocess.check_output(["git", "ls-files", "-z", "--cached", "--others",
                                     "--exclude-standard", "*.md"], cwd=root).decode().split("\0")
    documents = [root / path for path in files if path and (root / path).is_file()]
    check_navigation(root, documents)
    check_translations(root, documents)
    print(f"Markdown {len(documents)} 件の内部リンクとガイドへの経路を確認しました。", flush=True)

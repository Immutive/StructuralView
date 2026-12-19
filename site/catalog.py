"""Build the Playground pickers from the guides and the sources compiled by the CLI."""
from html import escape, unescape
import re

from markdown_it import MarkdownIt

from content import REPOSITORY, _highlight, _plain
from navigation import EXTRA_GUIDES, guides


# Short picker titles and field labels. Instructions and observations come from the guide.
LABELS = {
    "restock": (("Check shipment readiness", "Units of tea"), ("入庫と出荷判定", "お茶の入庫数")),
    "changes": (("Review a delivery change", "Revised case count at West"), ("配送の変更を確認する", "西ゲートの変更後のケース数")),
    "explore": (("Find warehouse stock", "Requested weight (kg)"), ("倉庫の在庫を探す", "出庫量（kg）")),
    "import": (("Compare supplier prices", "US price (USD)"), ("仕入先の価格を比較する", "米国の価格（USD）")),
    "rules": (("Track player substitutions", "Registration number"), ("選手の交代を調べる", "登録番号")),
    "pricing": (("Calculate subscription fees", "Extra units"), ("契約料金を計算する", "追加分の数量")),
    "inventory": (("Receive stock", "Units in rack A"), ("入荷分を棚に収める", "棚 A の在庫数")),
    "audit": (("Migrate bin selections", "Units in the first box"), ("棚の指定を移行する", "最初の箱の数量")),
    "catalog": (("Find a replacement product", "Replacement price"), ("後継商品を探す", "後継商品の価格")),
    "metadata": (("Review a public price card", "Product price"), ("公開する価格表を確認する", "商品代")),
    "preview": (("Preview a seating report", "Available seats"), ("空席のレポートを確認する", "空席数")),
    "localization": (("Compare floor and audit reports", "Units in the north bin"), ("現場と監査の表を比べる", "北の棚の在庫数")),
    "translation": (("Check French labels", "Shipping fee"), ("フランス語の訳を確認する", "送料")),
    "export": (("Export a packing list", "Units of tea"), ("梱包明細を出力する", "お茶の数量")),
}


def _task(cell, ja):
    # The link at the end doubles as the return path from the Playground.
    # 表の末尾のリンクを Playground の戻り先にも使う。
    text, _, link = cell.rpartition(" · ")
    match = re.fullmatch(r"\[`(\w+)`\]\(([^#)]+?)(\.ja)?\.md(#[^)]*)?\)", link)
    if not text.strip() or not match or bool(match[3]) != ja:
        raise ValueError(f"Missing goal or localized API guide: {cell}")
    api, target, _, section = match.groups()
    route = EXTRA_GUIDES.get(target.removeprefix("../") + ".md", f"docs/{target}/")
    if route not in {path for path, _, _ in guides(ja)}:
        raise ValueError(f"Unknown task guide: {link}")
    return text, api, route, section or ""


def _return_link(task, sample, ja):
    _, api, route, section = task
    if api not in sample["Search"].split():
        raise ValueError(f"Example does not mention {api} for {route}")
    labels = {path: title for path, title, _ in guides(ja)}
    return dict(Guide=("ja/" if ja else "") + route + section, GuideTitle=labels[route])


def _rows(root, stem, columns, ja):
    """Both guide languages must identify the same examples in the same order."""
    guides = []
    for suffix in (".md", ".ja.md"):
        path = root / "docs" / (stem + suffix)
        if not path.is_file():
            raise ValueError(f"Missing guide: {path.name}")
        lines = [line.strip() for line in path.read_text(encoding="utf-8").splitlines()
                 if line.lstrip().startswith("|")]
        if len(lines) >= 2 and re.fullmatch(r"\|(?:\s*---+\s*\|)+", lines[1]):
            lines = lines[2:]
        rows = []
        for line in lines:
            row = [part.strip() for part in line[1:-1].split("|")]
            if not line.endswith("|") or len(row) != columns or not all(row):
                raise ValueError(f"Invalid {path.name} row: {line}")
            row[2] = _task(row[2], suffix == ".ja.md")
            rows.append(row)
        guides.append(rows)

    def identity(row):
        return row[0], row[2][1:3], row[-1] if stem == "use-cases" else None

    if not guides[0] or list(map(identity, guides[0])) != list(map(identity, guides[1])):
        raise ValueError(f"Match the English and Japanese {stem} rows and source links.")
    return guides[int(ja)]


def _example(path, namespace, name, ja, prompts_required):
    code = path.read_text(encoding="utf-8")
    prompts = {}
    if prompts_required or code.startswith(("// Input:", "// Try:")):
        for tag in ("Input", "Try"):
            line, _, code = code.partition("\n")
            pair = re.fullmatch(rf"// {tag}: ([^|]+) \| ([^|]+)", line.strip())
            if not pair or not all(t.strip() for t in pair.groups()):
                raise ValueError(f"Expected English and Japanese {tag} in {path}")
            prompts[tag] = pair[int(ja) + 1].strip()
        code = code.lstrip()
    declarations = re.sub(r"//[^\n]*|/\*.*?\*/", "", code, flags=re.S)
    if (not re.search(rf"^namespace {re.escape(namespace)};", declarations, re.M)
            or not re.search(rf"^(?:public|internal) static class {name}\b", declarations, re.M)
            or not re.search(r"\bpublic static string Run\(int \w+\)", declarations)):
        raise ValueError(f"Wrong implementation for {path.name}")
    identifiers = sorted(set(re.findall(r"\b[A-Za-z_]\w*", code)))
    return dict(Code=_highlight(code, "csharp", ""), Search=" ".join(identifiers)), prompts


def entries(root, revision, ja):
    cases = root / "site/Scenarios"
    registry = (cases / "Samples.cs").read_text(encoding="utf-8")
    ids = re.findall(r"\bCase(\d+)\.Example\.Run\b", re.sub(r"//[^\n]*|/\*.*?\*/", "", registry, flags=re.S))
    expected = [f"{number:02}" for number in range(1, len(ids) + 1)]
    rows = _rows(root, "use-cases", 4, ja)
    files = {file.stem[4:] for file in cases.glob("Case*.cs")}
    if ids != expected or [row[0] for row in rows] != expected or files != set(expected):
        raise ValueError("Match the use cases, CaseNN.cs and Samples.cs in numeric order.")

    result = []
    blob = f"{REPOSITORY}/blob/{revision}/"
    for number, title, goal, source in rows:
        path = cases / f"Case{number}.cs"
        example, prompts = _example(path, f"Scenarios.Case{number}", "Example", ja, True)
        test = re.fullmatch(r"\[\S[^\]]*\]\(\.\./((?:tests/[\w.]+/[\w.]+\.cs|eng/verify_usage\.py))\)", source)
        target = root / test[1] if test else None
        if (not target or not target.is_file() or not target.resolve().is_relative_to(root.resolve())
                or (number == "39") != (target.name == "verify_usage.py")):
            raise ValueError(f"Missing verification source for Case{number}")
        result.append(dict(Title=title.replace("`", ""), Input=prompts["Input"], Hint=prompts["Try"],
                           **example, **_return_link(goal, example, ja),
                           Source=blob + path.relative_to(root).as_posix(), Test=blob + test[1]))
    return result


def workflow_registry(folder):
    program = (folder / "Program.cs").read_text(encoding="utf-8")
    program = re.sub(r"//[^\n]*|/\*.*?\*/", "", program, flags=re.S)
    body = re.search(r"\bexamples\s*=\s*new[^{;]*\{([^{}]*)\}\s*;", program)
    if not body:
        raise ValueError("Expected the examples dictionary in Workflows/Program.cs.")
    registry = {}
    for item in body[1].strip().removesuffix(",").split(","):
        binding = re.fullmatch(r'\["([a-z][a-z0-9-]*)"\]\s*=\s*(\w+)\.Run', item.strip())
        if not binding or binding[1] in registry or binding[2] in registry.values():
            raise ValueError(f"Invalid or duplicate workflow registration: {item.strip()}")
        registry[binding[1]] = binding[2]
    files = {path.stem for path in folder.glob("*.cs") if path.name != "Program.cs"}
    if files != set(registry.values()):
        raise ValueError(f"Match Program.cs to workflow files: {sorted(files ^ set(registry.values()))}")
    return registry


def workflows(root, revision, ja, results):
    folder = root / "examples/Workflows"
    registry = workflow_registry(folder)
    for label, data in (("results", results), ("labels", LABELS)):
        if not isinstance(data, dict) or data.keys() != registry.keys():
            raise ValueError(f"Match workflow {label} to Program.cs.")
    md = MarkdownIt()
    items = []
    unused = registry.copy()
    for source, action, goal in _rows(root, "workflows", 3, ja):
        link = re.fullmatch(r"\[([a-z][a-z0-9-]*)\]\(\.\./examples/Workflows/(\w+)\.cs\)", source)
        if not link or unused.pop(link[1], None) != link[2]:
            raise ValueError(f"Invalid, duplicate or mismatched workflow: {source}")
        key, name = link.groups()
        values = results[key]
        if (not isinstance(values, list) or len(values) != 99 or
                not all(isinstance(value, str) and value.strip() for value in values)):
            raise ValueError(f"Expected one result for each {key} input from 1 to 99.")
        labels = LABELS[key]
        if len(labels) != 2 or any(len(pair) != 2 or not all(isinstance(s, str) and s.strip() for s in pair)
                                   for pair in labels):
            raise ValueError(f"Expected English and Japanese labels for {key}.")
        title, label = labels[int(ja)]
        path = folder / (name + ".cs")
        example, prompts = _example(path, "Workflows", name, ja, False)
        example.update(_return_link(goal, example, ja))
        goal = goal[0]
        action, goal = (_plain(md.parseInline(text)[0]).strip() for text in (action, goal))
        if not action or not goal:
            raise ValueError(f"Missing workflow instructions for {key}.")
        hint = action.rstrip("。") + "。" + goal if ja else action + " " + goal
        items.append(dict(Key=key, Title=title, Input=prompts.get("Input", label), Hint=prompts.get("Try", hint),
                          **example, Source=f"{REPOSITORY}/blob/{revision}/examples/Workflows/{name}.cs", Results=values))
    if unused:
        raise ValueError(f"Missing workflows in guide: {sorted(unused)}")
    return items


def _link_rows(article, columns, update):
    """Only touch complete data rows from the Markdown renderer, never a number in another column."""
    def row(match):
        cells = re.findall(r"<td>(.*?)</td>", match[1], re.S)
        if len(cells) != columns or not all(unescape(re.sub(r"<[^>]+>", "", c)).strip() for c in cells):
            raise ValueError(f"Expected {columns} populated table cells: {match[0]}")
        update(cells)
        return "<tr>\n" + "".join(f"<td>{cell}</td>\n" for cell in cells) + "</tr>"

    html, count = re.subn(r"<tr>\s*(<td>.*?)</tr>", row, article["html"], flags=re.S)
    if not count or count * columns != article["html"].count("<td>"):
        raise ValueError("The table must link every example in complete rows.")
    return html


def link_workflows(article, local, ja, items):
    pending = {item["Key"]: item for item in items}
    if len(pending) != len(items):
        raise ValueError("Duplicate workflow keys.")

    def update(cells):
        link = re.fullmatch(r'<a href="([^"]+)">([a-z][a-z0-9-]*)</a>', cells[0])
        item = pending.pop(link[2], None) if link else None
        if not item or link[1] != item["Source"]:
            raise ValueError(f"Invalid workflow source link: {cells[0]}")
        label = "試す" if ja else "Try"
        title = escape(f"試す（{item['Title']}）" if ja else f"Try {link[2]}")
        cells[0] += (f' <a class="try-it" aria-label="{title}" href="{local}playground/?workflow={link[2]}">'
                     f'<span aria-hidden="true">▷</span> {label}</a>')

    html = _link_rows(article, 3, update)
    if pending:
        raise ValueError(f"Missing workflow links: {sorted(pending)}")
    article["html"] = html


def link_examples(article, route, local, ja, count):
    """Keep the original tests and add direct links to the compiled examples next to them."""
    if route == "docs/use-cases/":
        found = []

        def update(cells):
            number = cells[0]
            if not re.fullmatch(r"\d{2,}", number) or not re.fullmatch(r'<a href="[^"]+">.+</a>', cells[-1]):
                raise ValueError(f"Invalid case row for {number}.")
            found.append(number)
            title = f"例 {number} を試す" if ja else f"Try example {number}"
            cells[0] = (f'<a class="try-it" aria-label="{title}" href="{local}playground/?case={number}">'
                        f'<span aria-hidden="true">▷</span> {number}</a>')

        html = _link_rows(article, 4, update)
        if found != [f"{n:02}" for n in range(1, count + 1)]:
            raise ValueError("The case table does not link to every example.")
        article["html"] = html
    if route == "docs/public-types/":
        def links(cells):
            separator = "・" if ja else ", "
            numbers = cells[1].split(separator)
            seen = set()
            for number in numbers:
                if (not re.fullmatch(r"[0-9]{2,}", number) or not 1 <= int(number) <= count
                        or number != f"{int(number):02}" or number in seen):
                    raise ValueError(f"Unknown example {number} in public types.")
                seen.add(number)
            cells[1] = separator.join(f'<a href="{local}playground/?case={n}">{n}</a>' for n in numbers)

        article["html"] = _link_rows(article, 3, links)

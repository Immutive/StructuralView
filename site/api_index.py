"""Link each runtime signature to inspected, versioned sources in the public API guide."""
from collections import defaultdict
import csv
from html import escape
from pathlib import Path
import re

from content import REPOSITORY


def _rows(root, name):
    with (root / "artifacts/api-usage" / name).open(encoding="utf-8") as table:
        yield from csv.DictReader(table, delimiter="\t")


def _source(root, revision, location, label):
    path, line = location.rsplit(":", 1)
    file = Path(path)
    if (not line.isdigit() or file.suffix not in {".cs", ".razor"} or file.parts[0] not in {"examples", "site", "tests"}
            or ".." in file.parts or not (root / file).is_file()):
        raise ValueError(f"Expected a checked-in source location, got {location}")
    href = f"{REPOSITORY}/blob/{revision}/{path}#L{line}"
    return f'<a href="{escape(href)}">{label} · {escape(file.name)} L{line}</a>'


def member_index(root, revision, local, ja, total):
    def t(en, jp):
        return jp if ja else en

    cases = defaultdict(set)
    for row in _rows(root, "references.tsv"):
        match = re.fullmatch(r"site/Scenarios/Case(\d+)\.cs:\d+", row["source"])
        if match and row["evidence"] == "direct":
            if not 1 <= int(match[1]) <= total:
                raise ValueError(f"Missing scenario for {row['source']}")
            cases[row["member"]].add(match[1])

    kinds = {"sample": t("Examples", "実行例"), "test-only": t("Tests only", "テストのみ"),
             "other-only": t("Indirect references only", "属性・生成コードなど"),
             "none": t("No reference detected", "参照未検出")}
    labels = {"example": t("Example", "実行例"), "site": "Playground", "test": t("Test", "テスト")}
    rows = []
    for member in _rows(root, "members.tsv"):
        name, kind = member["member"], member["status"]
        links = [f'<a class="try-it" href="{local}playground/?case={n}">▷ {n}</a>' for n in sorted(cases[name])]
        links += [_source(root, revision, member[k], label) for k, label in labels.items() if member[k]]
        if kind != "sample":
            links.append(kinds[kind])
        rows.append(f'<li data-use="{kind}"><code>{escape(name)}</code><div>{" ".join(links)}</div></li>')
    if not rows or not cases:
        raise ValueError("No public usage data. Run eng/ApiUsage to inspect the compiled clients.")
    options = "".join(f'<option value="{key}">{label}</option>' for key, label in kinds.items())
    return f"""<details id="members" class="member-index">
<summary>{t("Inspect compiled references, including tests", "テストを含むビルド済みコードの参照を調べる")}</summary>
<p>{t("Try ByKey or RenderJson. Open a numbered example or jump to a call in the source.",
      "ByKey や RenderJson で検索し、番号から実行例を開くか、ファイル名から呼び出し箇所を確認できます。")}</p>
<div class="member-tools"><input type="search" id="member-name" placeholder="RenderJson"
 aria-label="{t('Member name', 'メンバー名')}"><select id="member-kind" aria-label="{t('Usage', '参照元')}">
<option value="">{t('All references', 'すべて')}</option>{options}</select>
<output for="member-name member-kind">{len(rows)} / {len(rows)}</output></div>
<ul tabindex="0" aria-label="{t('Public members', '公開メンバー')}">{"".join(rows)}</ul>
<p>{t("Static references in the compiled clients. Includes separate accessors and compiler-generated record methods. A reference does not establish runtime coverage. Attributes, visitor callbacks and virtual calls may have no direct call site.",
      "ビルドした利用側コードの静的な参照です。取得と設定を別々に数え、レコードの自動生成メソッドも含めています。実行した回数や分岐は分かりません。属性、ビジターの呼び出し、仮想呼び出しなどは直接の参照が現れない場合があります。")}</p>
</details>"""


def playground_index(root, revision, local, ja, signatures):
    def t(en, jp):
        return jp if ja else en

    rows = []
    for member, (name, uses) in sorted(signatures.items(), key=lambda p: p[1][0]):
        links = []
        for key in sorted(uses):
            query = "case" if key.isdigit() else "workflow"
            links.append(f'<a class="try-it" href="{local}playground/?{query}={key}">▷ {key}</a>')
        path, line = uses[sorted(uses)[0]]
        links.append(_source(root, revision, f"{path}:{line}", t("Source", "ソース")))
        rows.append(f'<li><code>{escape(name.replace("Immutive.StructuralView.", ""))}</code>'
                    f'<div>{" ".join(links)}</div></li>')
    return f"""<details id="playground-api" class="member-index" open>
<summary>{t("Find a Playground example by API", "API 名から Playground の例を探す")}</summary>
<p>{t("Search by type, method, property, attribute or enum value. Pick a number to run C# in the browser or a task name to explore results recorded with .NET.",
      "型、メソッド、プロパティ、属性、列挙値の名前で検索できます。番号を選ぶとブラウザーで C# が動きます。実務例の名前を選ぶと .NET で記録した結果を入力ごとに確認できます。")}</p>
<div class="member-tools"><input type="search" id="api-name" placeholder="ByKey"
 aria-label="{t('Search APIs', 'API を検索')}"><output for="api-name">{len(rows)} / {len(rows)}</output></div>
<ul tabindex="0" aria-label="{t('APIs and examples', 'API と実行例')}">{"".join(rows)}</ul>
</details>"""

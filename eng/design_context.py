"""Find evidence in the working tree. No generated index or network required."""
from collections import Counter
import json
from math import log
import re
import subprocess
import unicodedata

SOURCE = re.compile(r"\[`(\w+)`\]\(\.\./(src/[\w./-]+\.cs)\)")
TEST = re.compile(r"\]\(\.\./(tests/[\w./-]+\.cs)\)")


def prose(path):
    fenced = False
    for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        if line.startswith("```"):
            fenced = not fenced
        elif not fenced and line.strip():
            yield number, line


def changed_paths(root, base):
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=root, encoding="utf-8")

    commit = git("rev-parse", "--verify", "--end-of-options", base + "^{commit}").strip()
    return git("diff", "--name-only", "--no-renames", "-z", commit, "--").split("\0")[:-1]


def evidence(root, guide, cases):
    """Pair source symbols and tests in the same design paragraph."""
    links = Counter()
    for number, line in prose(root / guide):
        if "](../src/" not in line:
            continue
        sources, tests = SOURCE.findall(line), TEST.findall(line)
        where = f"{guide}:{number}"
        if len(sources) != line.count("](../src/") or not tests:
            raise ValueError(f"{where} 実装の識別子と検証先を同じ行にリンクしてください")
        for case in re.findall(r"\]\(\.\./site/Scenarios/Case(\d+)\.cs\)", line):
            if cases.get(int(case)) not in [root / t for t in tests]:
                raise ValueError(f"{where} Case{case} の検証先が利用場面の表と異なります")
        for symbol, path in sources:
            file = root / path
            if not file.resolve().is_relative_to(root.resolve()) or not file.is_file():
                raise ValueError(f"{where} {path}")
            if not re.search(rf"\b{symbol}\b", file.read_text(encoding="utf-8-sig")):
                raise ValueError(f"{where} {path} に {symbol} がありません")
            links[symbol, path, tuple(sorted(tests))] += 1
    return links


def check_design(root, cases):
    from product_review import values
    ids = []
    for english, name in enumerate(("design.ja.md", "design.md")):
        lines = (root / "docs" / name).read_text(encoding="utf-8-sig").splitlines()
        entries = list(values(lines, english))
        ids.append({code: sorted(TEST.findall(rule)) for _, code, _, _, rule, _ in entries})
        for i, code, _, _, _, names in entries:
            for goal in names:
                if f"| **{goal}** |" not in "\n".join(lines):
                    raise ValueError(f"{name}:{i} {code} 採用目的を確認してください: {goal}")
    if ids[0] != ids[1]:
        raise ValueError("提供価値の ID と検証先を日英で確認してください")
    en = evidence(root, "docs/design.md", cases)
    ja = evidence(root, "docs/design.ja.md", cases)
    if not en and not ja:
        raise ValueError("docs/design.md に実装と検証先のリンクがありません")
    if en != ja:
        raise ValueError(f"設計と検証先の対応を日英で確認してください。{list(en-ja)} / {list(ja-en)}")


def terms(text):
    words = set()
    for part in re.findall(r"[A-Za-z_][A-Za-z_0-9]*|[一-龯々ぁ-んァ-ヺー]+",
                           unicodedata.normalize("NFKC", text)):
        if part.isascii():
            words.add(part.lower())
        else:
            words.update(part[i:i+2] for i in range(len(part)-1))
    return words


def passages(root):
    for file in sorted((root / "docs").glob("*.ja.md")):
        path = file.relative_to(root).as_posix()
        for number, line in prose(file):
            if line.startswith(("#", "<", "[English]")):
                continue
            related = re.findall(r"\]\(\.\./([\w./-]+\.cs)\)", line)
            if file.name == "use-cases.ja.md" and (m := re.match(r"\|\s*(\d+)\s*\|", line)):
                case = f"site/Scenarios/Case{int(m[1]):02}.cs"
                related.append(case)
                line += " " + case
            yield path, number, line, related
    for folder in ("src/StructuralView", "site/Scenarios"):
        prefix = ("// Input:", "// Try:") if folder.startswith("site") else "public "
        for file in sorted((root / folder).glob("*.cs")):
            for number, line in enumerate(file.read_text(encoding="utf-8-sig").splitlines(), 1):
                if line.strip().startswith(prefix):
                    yield file.relative_to(root).as_posix(), number, line.strip(), []


def bindings(root):
    path = root / "artifacts/playground-api/members.json"
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        for record in data.values():
            for hit in record["Uses"]:
                yield hit["File"], hit["Line"], "Roslyn " + record["Signature"], []
    except (OSError, AttributeError, TypeError, KeyError, ValueError) as error:
        raise ValueError(f"{path} を確認してください。check site で再生成できます") from error


def context(root, change, paths, roslyn=False, budget=None):
    query = terms(change)
    paths = {p.replace("\\", "/").removeprefix("./") for p in paths}
    if not query and not any(paths):
        raise ValueError("--change に検索語を指定するか --path を指定してください")
    if budget is not None:
        if budget < 1:
            raise ValueError("--budget は正の整数です")
        try:
            import tiktoken
        except ImportError as error:
            raise ValueError("--budget には tiktoken が必要です") from error
        encoding = tiktoken.get_encoding("o200k_base")

    rows = list(passages(root))
    if roslyn:
        rows.extend(bindings(root))
    keys = [terms(line) for _, _, line, _ in rows]
    counts = Counter(word for words in keys for word in words)
    weights = {w: log(1 + len(rows) / (counts[w] + 1)) for w in query}
    ranked = []
    for (path, number, line, related), words in zip(rows, keys):
        score = sum(weights[w] for w in sorted(query & words))
        if paths.intersection(related) or path in paths:
            score += 20
        if score > 0:
            if SOURCE.search(line) or line.startswith("Roslyn "):
                score *= 2
            ranked.append((-score, path, number, line))
    result = ""
    guide = root / "docs/design.ja.md"
    if guide.exists():
        from product_review import review
        hint = review(change, paths, guide.read_text(encoding="utf-8-sig").splitlines())
        if budget is None or len(encoding.encode(hint, disallowed_special=())) <= budget // 3:
            result = hint
    seen = set()
    for _, path, number, line in sorted(ranked):
        key = (path, number, line) if line.startswith("Roslyn ") else line
        if key in seen:
            continue
        candidate = result + f"[{path}#L{number}] {line}\n"
        if budget is None:
            if len(candidate) > 1800:
                continue
        elif len(encoding.encode(candidate, disallowed_special=())) > budget:
            continue
        result = candidate
        seen.add(key)
        if budget is not None and budget - len(encoding.encode(result, disallowed_special=())) < 8:
            break
    return result

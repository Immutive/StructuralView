"""Read the concept guide, without maintaining a separate index."""
import re

HEADER = "| 価値 | 基本概念 | 守る条件 | 採用目的 |"


def values(lines, english=False):
    header = "| Value | Concept | Constraint | Goal |" if english else HEADER
    if header not in lines:
        return
    seen = set()
    start = lines.index(header) + 2
    for i in range(start, len(lines)):
        if not lines[i].startswith("|"):
            break
        cells = [s.strip() for s in lines[i].strip("|").split("|")]
        if len(cells) != 4 or not all(cells):
            raise ValueError(f"L{i+1} 提供価値の列を確認してください")
        value, concept, rule, names = cells
        code = value.split()[0]
        if not re.fullmatch(r"V[0-9]{2,}", code) or code in seen:
            raise ValueError(f"L{i+1} 提供価値の ID を確認してください")
        seen.add(code)
        yield i+1, code, value, concept, rule, names.split(", " if english else "、")
    if not seen:
        raise ValueError("提供価値が空です")


def review(change, paths, lines):
    """Suggest inspection scope. A match never authorizes a change."""
    if HEADER not in lines:
        return ""
    text = change + " " + " ".join(sorted(paths))

    def hit(pattern):
        return re.search(pattern, text, re.I)

    layers = set()
    if hit("再定義|存在意義|提供価値|対象ユーザー|位置付け|product vision"):
        layers.update([0, 1, 2])
    if hit("概念|責務|統合|一本化|共通化|多言語|翻訳|localiz|StructureDisplayResource|design[.]"):
        layers.add(1)
    if hit("追加|対応|要件|保存|挙動|仕様|使いたい|できるよう|use-cases|Scenarios"):
        layers.update([2, 5])
    if hit("可能に|できるよう|機能追加|既定で|サポート|support for"):
        layers.update([2, 4, 5])
    if hit("公開|API|属性|簡素化|廃止|統合|一本化|破壊的|Attribute|Generator|compat/"):
        layers.update([3, 4, 5])
    if hit("高速|性能|最適化|割り当て|メモリ|不具合|修正|src/|benchmarks/|performance|optimi[sz]"):
        layers.update([4, 5])
    if hit("tests/|テスト|回帰"):
        layers.add(5)
    docs = []
    if 0 in layers or hit("README|EDITORIAL|トップページ|入門"):
        docs.append("README・Pages トップ")
    if 1 in layers:
        docs.append("概念設計")
    if layers & {2, 3} or hit("docs/|site/|Playground|ガイド|文書"):
        docs.append("利用ガイド・Playground")
    if hit("下書き|貼り付け|ペースト|draft|paste"):
        text += " 編集"
    if hit("多言語|翻訳|localiz|StructureDisplayResource"):
        text += " 多言語化"
    if hit("高速|性能|最適化|割り当て|メモリ|performance|optimi[sz]"):
        text += " 評価"
    matches = []
    for _, code, _, concept, rule, _ in values(lines):
        words = re.findall(r"[A-Za-z]{4,}|[一-龯ァ-ヺー]{2,}", concept)
        if any(w.lower() in text.lower() for w in words) or code in text:
            text_rule = re.sub(r"\[([^]]+)\]\([^)]+\)", r"\1", rule)
            matches.append(f"{code} {concept}　{text_rule}")
    if not (layers or docs or matches):
        return ""
    scope = " ".join(f"L{x}" for x in sorted(layers)) or "要調査"
    return "照合候補（未確定） " + " ・ ".join([scope, *docs]) + "\n" + "".join(m+"\n" for m in matches)

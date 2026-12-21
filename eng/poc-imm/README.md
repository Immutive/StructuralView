# ImmutabilityAnalyzer — P0

Opt-in field analysis / 属性を明示した型のインスタンス状態を検査する試作。

- IMM001: writable instance field (including auto-property backing fields), array, List, Dictionary or HashSet reachable through inspected fields. Includes private caches.
- IMM002: unknown type, open inheritance, unverified base, unconstrained type parameter or depth limit. A read-only interface does not prove ownership.
- 認識する既知型は int, decimal, bool, string, DateOnly, enum。Nullable と ImmutableArray は要素も再帰検査する。sealed で基底が object の対象型をたどり、同じ型への再帰は既に検査中の経路で止める。入力インスタンスが非循環とは保証しない。検査範囲内では可変を不明より優先する。
- 静的状態、計算プロパティの純粋性、unsafe、所有権、比較器、スレッド安全性は対象外。無警告は完全な証明ではない。
- Run dotnet run --project eng/poc-imm -c Release -f net10.0 or net11.0. Five repository fixtures are loaded as source. The three additional fixtures isolate declarations, remove unrelated attributes and mark selected types in memory. No product model is modified.

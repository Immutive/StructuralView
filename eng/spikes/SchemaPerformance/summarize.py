"""同じ環境で 3 回実行した結果を、操作ごとに集計する。"""
import csv
from statistics import median
import sys


def read(filename):
    with open(filename, encoding="utf-8") as stream:
        environment = next(stream).rstrip()
        rows = csv.DictReader((line for line in stream if not line.startswith("#")), delimiter="\t")
        return environment, list(rows)


if len(sys.argv) != 4:
    raise SystemExit("python3 summarize.py run1.tsv run2.tsv run3.tsv")

runs = [read(filename) for filename in sys.argv[1:]]
if len({env for env, _ in runs}) != 1 or any(len(rows) != 64 for _, rows in runs):
    raise ValueError("同じ環境・ビルドで取得した全 64 条件の測定結果が必要です。")

out = csv.writer(sys.stdout, delimiter="\t", lineterminator="\n")
out.writerow(["changed", "method", "case", "median_us", "time_ratio", "B/op", "alloc_ratio",
              "run1_us", "run2_us", "run3_us", "min_us", "max_us", "keys", "prices", "quantities", "costs",
              "gen2", "operations"])
baselines = {}
for rows in zip(*(records for _, records in runs)):
    common = {tuple(row[key] for key in ("changed", "method", "case", "keys", "prices", "quantities", "costs"))
              for row in rows}
    if len(common) != 1:
        raise ValueError("対応する条件または取得回数が一致しません。")
    changed, method, name, *calls = common.pop()
    times = [float(row["median_us"]) for row in rows]
    us = median(times)
    allocated = median(int(row["B/op"]) for row in rows)
    base_us, base_bytes = baselines.setdefault((changed, method), (us, allocated))
    out.writerow([changed, method, name, f"{us:.3f}", f"{us / base_us:.4f}", allocated,
                  f"{allocated / base_bytes:.4f}", *times, min(float(row["min_us"]) for row in rows),
                  max(float(row["max_us"]) for row in rows), *calls,
                  sum(int(row["gen2"]) for row in rows), sum(int(row["iterations"]) * 13 for row in rows)])

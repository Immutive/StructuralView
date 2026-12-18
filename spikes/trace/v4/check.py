"""Replay scores, validate the evidence used in the review and check the optional follow-up."""
from pathlib import Path
import subprocess,json,sys
import tiktoken
here=Path(__file__).resolve().parent
root=here.parents[2]
for d in (here,here/'limited'):
    actual=json.loads(subprocess.check_output([sys.executable,'score.py'],cwd=d))
    original=json.loads((d/'results.json').read_text())
    for report in [actual,original]:
        for group in report['groups'].values():
            group.pop('validation_ms')
    if actual!=original:
        raise ValueError(f"Recheck snapshots and token counts in {d}")
    print(d.name,actual['agreement'],actual['pairs'])
lines=[line for line in (root/'docs/compatibility.ja.md').read_text().splitlines()
       if line.startswith('- **breaking-change — キーの重複**')]
if len(lines)!=1:
    raise ValueError("Review the compatibility source")
print('o200k_base',len(tiktoken.get_encoding('o200k_base').encode(lines[0])))
print(lines[0])

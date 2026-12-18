"""Edit costs for representative updates. Never write the checkout."""
import difflib
import json
from pathlib import Path
import shutil
import sys
import tempfile
sys.path.insert(0,str(Path(__file__).resolve().parent.parent/'v2'))
import trace_v2 as t

raw=t.MODEL.read_text(encoding='utf8')
catalog=t.evidence(t.ROOT)

def validate(root,source):
    model=t.graph(source)
    symbols={name for row in model.values() for name in row.get("api",[])}
    return t.bind(model,catalog,t.declarations(root,symbols))

def lines(a,b):
    return sum(line[:2] in ('+ ','- ') for line in difflib.ndiff(a.splitlines(),b.splitlines()))

def rejected(action):
    try:
        action()
    except ValueError:
        return True
    raise RuntimeError("expected rejection")

with tempfile.TemporaryDirectory() as folder:
    root=Path(folder)
    src=root/'src/StructuralView'
    shutil.copytree(t.ROOT/'src/StructuralView',src,ignore=shutil.ignore_patterns('obj','bin'))
    base=validate(root,raw)
    renamed=src/'Renamed.cs'
    (src/'StructureDisplayComparison.cs').rename(renamed)
    assert base==validate(root,raw)
    # Rename the API in the declaration and its consumers for this binding experiment.
    renamed.write_text(renamed.read_text(encoding='utf8').replace('HiddenChangeCount','HiddenTotal'),encoding='utf8')
    for entry in catalog.values():
        entry['members']=['HiddenTotal' if v=='HiddenChangeCount' else v for v in entry['members']]
    rejected(lambda:validate(root,raw))
    updated=raw.replace('HiddenChangeCount','HiddenTotal')
    validate(root,updated)
    opposite=updated.replace('総数に含める','総数から除く')
    validate(root,opposite)
    diff=t.delta(t.graph(updated),t.graph(opposite))
    assert 'R-HIDE' in diff
    extended=updated+'''  U-PARTIAL:
    text: 左右で異なる表示条件を使用して件数を確認する
    origin: inferred
    contributes_to: [G-REVIEW]
    cases: [31]
'''
    extended=extended.replace('derived_from: [U-HIDE]','derived_from: [U-HIDE, U-PARTIAL]')
    validate(root,extended)
    print(json.dumps(dict(file_move=0,api_rename=lines(raw,updated),
          reversed_requirement=lines(updated,opposite),reversal_passes_structure=True,
          new_use_of_existing_rule=lines(updated,extended)),indent=2))

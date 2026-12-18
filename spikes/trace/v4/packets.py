import json,sys,yaml
from pathlib import Path
here=Path(__file__).resolve().parent
root=here.parents[2]
def materials(rows):
    lean=[{k:v for k,v in r.items() if k not in ('file','detail')} for r in rows]
    return ['', '\n'.join(r['text'] for r in rows),*[yaml.safe_dump(x,allow_unicode=True,sort_keys=False,width=500) for x in (lean,rows)]]
def parts():
    design=(root/'docs/design.ja.md').read_text().splitlines()
    parts={'principles':design[:38], 'matching':design[109:145], 'display':design[149:164],
           'rules':design[166:191],'history':['Issue #16 https://github.com/Immutive/StructuralView/issues/16',
           '「#43 計算項目と数式の調査結果」 計算方法、数式やスクリプトの解釈、丸め、式の保存はアプリで決める。結果は Scalar で登録する。引数の数ごとの型付きラムダ、WithCalculation、数式処理の製品化をいったん見送る。',
           'https://github.com/Immutive/StructuralView/issues/43#issuecomment-7728097248']}
    for k,p in [('output','src/StructuralView/StructureDisplayOutput.cs'),('pricing','examples/ViewComposition/PricedLine.cs'),('migration','site/Scenarios/Case47.cs'),('counts','site/Scenarios/Case49.cs')]:
        parts[k]=(root/p).read_text().splitlines()
    return {k:'\n'.join(v) for k,v in parts.items()}
def intro(note):
    return (here/'tasks.txt').read_text()+'\n'+note+'\n任意の参照先。必要なものだけ指定可。\nprinciples 概念設計冒頭 / matching 要素と評価 / display 表示と出力 / rules 永続化と計算 / history 開発判断記録 / output 出力API / pricing 計算の例 / migration 移行の例 / counts 比較の例'
if __name__=='__main__':
    folder=Path(sys.argv[1])
    for i,code in enumerate(sys.argv[2:]):
        d=folder/code
        d.mkdir(parents=True,exist_ok=True)
        (d/'input').write_text(intro(materials(yaml.safe_load((here/'cards.yaml').read_text()))[i]))
        (d/'lookup').write_text('import sys,json,pathlib\nd=pathlib.Path(__file__).parent\ndata=json.loads((d/"data").read_text())\nfor k in sys.argv[1:]:\n print(data[k])\n with (d/"used").open("a") as f:print(k,file=f)\n')
        (d/'data').write_text(json.dumps(parts()))

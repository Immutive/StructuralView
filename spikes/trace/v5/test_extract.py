import json,os,subprocess,sys,tempfile,unittest
from pathlib import Path
from extract import Index,ROOT,HERE,count
from distribute import queries

class Extraction(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.index=Index()
    def test_all_limits(self):
        for q in queries:
            for budget in [0,1,64,256,512,768,1024,1536,2000]:
                result=self.index.extract(q,budget)
                self.assertLessEqual(count(result),budget)
                if budget>=256:self.assertTrue(result)
    def test_unrelated(self):
        self.assertFalse(self.index.extract("xxxxyyzztag",256))
    def test_updates(self):
        with tempfile.TemporaryDirectory() as name:
            root=Path(name)
            (root/'docs').mkdir()
            p=root/'docs/x.ja.md'
            p.write_text('# Guide\nSyntheticAlpha は旧設定を使う。\n',encoding='utf8')
            self.assertIn('x.ja.md#L2',Index(root).extract('SyntheticAlpha',256))
            p=p.rename(root/'docs/y.ja.md')
            p.write_text('# Guide\n\nSyntheticAlpha は新設定を使う。\n',encoding='utf8')
            result=Index(root).extract('SyntheticAlpha',256)
            self.assertIn('y.ja.md#L3',result)
            self.assertNotIn('旧設定',result)
            p.unlink()
            self.assertEqual('',Index(root).extract('SyntheticAlpha',256))
    def test_cli(self):
        cmd=[sys.executable,'eng/dev.py','context','--change','列挙キーの保存形式を変更したい','--budget']
        out=subprocess.check_output(cmd+['256'],cwd=ROOT).decode('utf8')
        self.assertIn('compatibility.ja.md',out)
        self.assertLessEqual(count(out),256)
        for b in ['-1','bad']:
            self.assertNotEqual(subprocess.run(cmd+[b],cwd=ROOT,capture_output=True).returncode,0)
    def test_design_and_default(self):
        q='HiddenChangeCount 非表示 送料 比較結果の総数'
        out=subprocess.check_output([sys.executable,'eng/dev.py','context','--change',q],cwd=ROOT).decode('utf8')
        self.assertEqual(out,self.index.extract(q,1024))
        self.assertIn('A-HIDE',out)
        self.assertIn('knowledge.yaml',out)
        self.assertIn('docs/',out)

    def test_reports(self):
        for trial,d in [('',HERE),('followup',HERE/'followup')]:
            out=subprocess.check_output([sys.executable,'score.py'],cwd=HERE,env=dict(os.environ,SV_TRIAL=trial))
            self.assertEqual(json.loads(out),json.loads((d/'results.json').read_text()))
if __name__=='__main__': unittest.main()

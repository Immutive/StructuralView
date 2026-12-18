"""Separate challenge set. Import before building the disposable projects."""
import build
import json
from pathlib import Path
import subprocess
import sys

extra = [
 ("inspect","Definitions","StructureSchema.InspectCore/1","=> inspect(input);","=> global::Probe.Mode == \"inspect\" ? throw new InvalidOperationException() : inspect(input);"),
 ("compare","Definitions","StructureSchema.CompareCore/2","=> compare(before, after);","=> global::Probe.Mode == \"compare\" ? throw new InvalidOperationException() : compare(before, after);"),
 ("summary","Engine/RenderEventSummary","RenderEventSummary.Create/2","ArgumentNullException.ThrowIfNull(renderedRows);","if (global::Probe.Mode == \"summary\") throw new InvalidOperationException(); ArgumentNullException.ThrowIfNull(renderedRows);"),
 ("selector","Engine/FieldSelection","ElementSelector.ByKey/3","=> new(scope, keyType: keyType, key: key);","=> global::Probe.Mode == \"selector\" ? throw new InvalidOperationException() : new(scope, keyType: keyType, key: key);"),
 ("materialize","StructureTree","StructureTree.Materialize/0","Materialize() => root.Value;","Materialize() => global::Probe.Mode == \"materialize\" ? throw new InvalidOperationException() : root.Value;")
]

if __name__=="__main__":
    build.prepare()
    for k,f,_,old,new in extra:
        file=build.work/'Lib'/(f+'.cs')
        text=file.read_text(encoding='utf-8-sig')
        assert text.count(old)==1,k
        file.write_text(text.replace(old,new),encoding='utf8')
    (build.work/'targets.json').write_text(json.dumps({x[0]:x[2] for x in extra}))
    subprocess.run(['dotnet','build','-m:1','-c','Release','--no-restore','obj/fixture/Cases/Cases.csproj'],check=True)

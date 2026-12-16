"""Compare both runtime builds with the same visitor code. Run from a full checkout."""
import io
from pathlib import Path
import shutil
import statistics as stats
import subprocess
import sys
import tarfile
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[2]
output = root / 'artifacts' / 'visit-boundaries'
refs = ('d59f80b', '3bf09df')
frameworks = ('net10.0', 'net11.0')


def run(*args):
    print('+', *args, file=sys.stderr, flush=True)
    return subprocess.check_output(args, cwd=root, text=True)


def build(folder, *args):
    try:
        run('dotnet', 'build', folder, '-c', 'Release', '-warnaserror', '-m:2', *args)
    except subprocess.CalledProcessError as failure:
        print(failure.output, file=sys.stderr)
        raise


def prepare(folder, ref):
    archive = subprocess.check_output(['git', 'archive', ref, 'src', 'global.json',
                                       'Directory.Build.props'], cwd=root)
    with tarfile.open(fileobj=io.BytesIO(archive)) as source:
        source.extractall(folder, filter='data')
    project = folder / 'eng/spikes/VisitBoundaries/Probe'
    shutil.copytree(here / 'Probe', project, ignore=shutil.ignore_patterns('bin', 'obj'))
    return project


def compare(projects, framework, check):
    runner = here / 'Compare/bin/Release' / framework / 'Compare.dll'
    folders = [p / 'bin/Release' / framework for p in projects]
    if check:
        data = run('dotnet', runner, 'check', *folders)
        (output / f'{framework}-reads.tsv').write_text('case\tcount\tId\tPrice\tWeight\n' + data)
        return
    mode = 'isolate' if '--isolate' in sys.argv else 'time'
    prefix = 'isolate-' if mode == 'isolate' else ''
    rows = {}
    for order in (0, 1):
        data = run('dotnet', runner, mode, *(reversed(folders) if order else folders))
        (output / f'{prefix}{framework}-{order}.tsv').write_text('case\tsample\tside\treps\tus\tB\n' + data)
        for line in data.splitlines():
            name, i, side, reps, us, size = line.split('\t')
            rows.setdefault(name, {})[order, int(i), int(side) ^ order] = float(us), float(size)
    for case, values in rows.items():
        groups = [[values[order, i, k] for order in (0, 1) for i in range(17)] for k in (0, 1)]
        times = [[elapsed for elapsed, size in group] for group in groups]
        ratios = [b / a for a, b in zip(*times)]
        fields = [framework, case]
        for group in times + [ratios]:
            fields.extend(f'{n:.4f}' for n in stats.quantiles(group, n=4, method='inclusive'))
        fields.extend(str(stats.median(size for elapsed, size in group)) for group in groups)
        print('\t'.join(fields), flush=True)


if __name__ == '__main__':
    output.mkdir(parents=True, exist_ok=True)
    for ref in refs:
        print(run('git', 'rev-parse', '--verify', ref + '^{commit}').strip(), file=sys.stderr)
    print(run('dotnet', '--list-runtimes'), file=sys.stderr)
    build(here / 'Compare')
    print('runtime\tcase\told_p25\told_us\told_p75\tnew_p25\tnew_us\tnew_p75\tratio_p25\tratio\tratio_p75\told_B\tnew_B')
    with tempfile.TemporaryDirectory(dir=output) as temp:
        projects = [prepare(Path(temp) / ref, ref) for ref in refs]
        for check in (True, False):
            for project in projects:
                build(project, '-p:CountReads=' + str(check).lower())
            for framework in frameworks:
                compare(projects, framework, check)
            if check and '--check-only' in sys.argv:
                break

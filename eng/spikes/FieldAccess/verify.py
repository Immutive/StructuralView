"""Compile the same models twice. Exercise both versions from a separate assembly."""
import argparse
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "artifacts"
CONSUMER = ROOT / "Consumer"


def build(name, *options, reject=False):
    command = ["dotnet", "build", str(CONSUMER), "-c", "Release", "-m:2", "-warnaserror",
               "--artifacts-path", str(OUT / name), "-p:FieldTrial=" + str(name != "base").lower(), *options]
    process = subprocess.run(command, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if reject:
        program = (CONSUMER / "Program.cs").read_text().splitlines()
        expected = {(i, "CS" + code) for i, code in zip(
            [n for n, line in enumerate(program, 1) if line.startswith("_ = ")],
            ["1503", "1061", "1503", "1061"], strict=True)}
        errors = {(int(i), code) for i, code in re.findall(r"Program.cs\((\d+),\d+\).*?(CS\d+)", process.stdout)}
        if process.returncode == 0 or expected != errors:
            raise RuntimeError(process.stdout)
        print("4 invalid selections rejected by the compiler")
    elif process.returncode:
        raise RuntimeError(process.stdout)


def inspect(mode):
    sources = list((OUT / mode / "obj/Models").rglob("*.StructureView.g.cs"))
    if len(sources) != 5:
        raise RuntimeError(sources)
    for source in sorted(sources):
        text = source.read_bytes()
        print(f"{mode} {source.name.split('.')[1]} {len(text.splitlines())} lines {len(text)} B")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--aot", action="store_true")
    args = parser.parse_args()
    for mode in ["base", "trial"]:
        build(mode)
        inspect(mode)
    build("invalid", "-f", "net10.0", "-p:NegativeCases=true", reject=True)
    build("paired", "-p:Pair=true")
    for framework in ["net10.0", "net11.0"]:
        print(framework, flush=True)
        for mode in ["base", "trial", "paired"]:
            binary = OUT / mode / "bin/Consumer" / ("release_" + framework) / "Consumer.dll"
            subprocess.run(["dotnet", str(binary), str(OUT / "selection.json"),
                            "save" if mode == "base" else "restore"], check=True)
    if args.aot:
        subprocess.run(["dotnet", "publish", str(CONSUMER), "-c", "Release", "-f", "net10.0", "-r", "linux-x64",
                        "-p:FieldTrial=true", "-p:TrialAot=true", "-warnaserror", "-m:1",
                        "--artifacts-path", str(OUT / "native"), "-o", str(OUT / "publish")], check=True)
        subprocess.run([str(OUT / "publish/Consumer"), str(OUT / "selection.json"), "restore"], check=True)


if __name__ == "__main__":
    main()

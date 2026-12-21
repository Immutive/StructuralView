"""Build the candidate and exercise a clean package-only consumer from the local feed."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from zipfile import ZipFile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent

def run(args, cwd=ROOT, env=None):
    subprocess.run(args, cwd=cwd, env=env, check=True)

with tempfile.TemporaryDirectory() as temporary:
    folder = Path(temporary)
    feed = folder / "feed"
    version = "0.0.1-localization-poc"
    run(["dotnet", "pack", str(ROOT / "src/Immutive.Localization"), "-c", "Release",
         "-p:Version=" + version, "-o", str(feed)])
    package, = feed.glob("*.nupkg")
    with ZipFile(package) as archive:
        manifest, = [n for n in archive.namelist() if n.endswith(".nuspec")]
        root = ET.fromstring(archive.read(manifest))
        if root.findall(".//{*}dependency"):
            raise RuntimeError("Localization must have no package dependencies")
    env = dict(os.environ, NUGET_PACKAGES=str(folder / "packages"), DOTNET_TieredCompilation="0")
    shutil.copy(ROOT / "global.json", folder)
    for tfm in ("net10.0", "net11.0"):
        consumer = folder / tfm
        consumer.mkdir()
        for pattern in ("*.cs", "*.resx"):
            for path in HERE.glob(pattern):
                shutil.copy(path, consumer)
        (consumer / "Probe.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>{tfm}</TargetFramework><OutputType>Exe</OutputType>
<RootNamespace>LocalizationProbe</RootNamespace><ImplicitUsings>enable</ImplicitUsings>
<Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup>
<ItemGroup><PackageReference Include="Immutive.Localization" Version="{version}" /></ItemGroup>
</Project>""", encoding="utf-8")
        run(["dotnet", "restore", "--source", str(feed)], consumer, env)
        run(["dotnet", "run", "--no-restore", "-c", "Release"], consumer, env)

"""Build the Windows Playground against a clean package feed and exercise both native controls."""
import os
from pathlib import Path
import shutil
import sys
import subprocess
from tempfile import TemporaryDirectory
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from editing_packages import EDITING_PACKAGES

ROOT = Path(__file__).resolve().parents[1]
SAMPLE = ROOT / "examples/DesktopPlayground"


def verify():
    with TemporaryDirectory() as folder:
        root = Path(folder)
        feed = root / "feed"
        feed.mkdir()
        for name in (*EDITING_PACKAGES, "StructuralView.WinForms", "StructuralView.Wpf"):
            subprocess.run(["dotnet", "pack", ROOT / "src" / name, "-c", "Release", "-o", feed, "-m:1"],
                           cwd=ROOT, check=True)
        for name in ("WinForms", "Wpf"):
            package, = feed.glob(f"Immutive.StructuralView.{name}.*.nupkg")
            with ZipFile(package) as archive:
                manifest, = [s for s in archive.namelist() if s.endswith(".nuspec")]
                xml = ET.fromstring(archive.read(manifest))
                if {d.get("id") for d in xml.findall(".//{*}dependency")} != {"Immutive.StructuralView.Editing"}:
                    raise RuntimeError(f"Unexpected dependency: {package.name}")
                version = xml.findtext(".//{*}version")
        shutil.copy(SAMPLE / "Program.cs", root)
        shutil.copy(ROOT / "examples/EditingDomain/Shipment.cs", root)
        for resource in (ROOT / "examples/EditingDomain").glob("ShipmentText*.resx"):
            shutil.copy(resource, root)
        project = ET.parse(SAMPLE / "DesktopPlayground.csproj")
        ET.SubElement(project.find("PropertyGroup"), "RootNamespace").text = "EditingDomain"
        for setting in ("Nullable", "ImplicitUsings"):
            ET.SubElement(project.find("PropertyGroup"), setting).text = "enable"
        items = project.find("ItemGroup")
        items.clear()
        for name in ("StructuralView", "StructuralView.WinForms", "StructuralView.Wpf"):
            ET.SubElement(items, "PackageReference", Include="Immutive." + name, Version=f"[{version}]")
        project.write(root / "Play.csproj")
        env = dict(os.environ, NUGET_PACKAGES=str(root / "packages"))
        subprocess.run(["dotnet", "restore", "--source", feed], cwd=root, env=env, check=True)
        subprocess.run(["dotnet", "build", "--no-restore", "-c", "Release", "-warnaserror", "-m:1"],
                       cwd=root, env=env, check=True)
        if os.name == "nt":
            flags = ["--clipboard"] if "--clipboard" in sys.argv else []
            subprocess.run(["dotnet", "bin/Release/net10.0-windows/Play.dll", "--check", *flags],
                           cwd=root, env=env, check=True, timeout=90)


if __name__ == "__main__":
    verify()

"""Build a model and a separate app from the local packages, without repository project references."""
from pathlib import Path
from tempfile import TemporaryDirectory
import os
import shutil
import subprocess
import sys
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from editing_packages import EDITING_PACKAGES

ROOT = Path(__file__).resolve().parents[1]


def verify():
    with TemporaryDirectory() as tmp:
        root = Path(tmp)
        feed = root / "feed"
        feed.mkdir()
        for name in (*EDITING_PACKAGES, "StructuralView.Blazor"):
            subprocess.run(["dotnet", "pack", ROOT / "src" / name, "-c", "Release", "-o", feed,
                            "-m:1"], cwd=ROOT, check=True)
        blazor, = feed.glob("Immutive.StructuralView.Blazor.*.nupkg")
        with ZipFile(blazor) as archive:
            for asset in ("editor.css", "report.js", "grid.js"):
                source = ROOT / "src/StructuralView.Blazor/wwwroot" / asset
                if archive.read("staticwebassets/" + asset) != source.read_bytes():
                    raise RuntimeError(f"Unexpected Blazor asset: {asset}")
        package, = feed.glob("Immutive.StructuralView.Editing.*.nupkg")
        with ZipFile(package) as archive:
            manifest, = (p for p in archive.namelist() if p.endswith(".nuspec"))
            metadata = ET.fromstring(archive.read(manifest))
            version = metadata.findtext(".//{*}version")
            if sorted(n.get("id") for n in metadata.findall(".//{*}dependency")) != [
                "Immutive.StructuralView", "Immutive.StructuralView.Validation"
            ]:
                raise RuntimeError("Unexpected Editing package dependencies")
        env = dict(os.environ, NUGET_PACKAGES=str(root / "packages"))
        if (ROOT / "global.json").exists():
            shutil.copy(ROOT / "global.json", root)
        for project, file, references in (
            ("Legacy", "examples/LegacyOrders/Order.cs", ""),
            ("Domain", "examples/EditingDomain/Shipment.cs",
             f'<PackageReference Include="Immutive.StructuralView" Version="[{version}]" />'
             f'<PackageReference Include="Immutive.StructuralView.Editing" Version="[{version}]" />'),
            ("Consumer", "tests/EditingContracts/Program.cs", '<ProjectReference Include="../Domain/Domain.csproj" /><ProjectReference Include="../Legacy/Legacy.csproj" />')
        ):
            directory = root / project
            directory.mkdir()
            shutil.copy(ROOT / file, directory)
            if project == "Domain":
                for resource in (ROOT / "examples/EditingDomain").glob("ShipmentText*.resx"):
                    shutil.copy(resource, directory)
                shutil.copy(ROOT / "examples/EditingDomain/ProductEditor.cs", directory)
                shutil.copy(ROOT / "examples/EditingDomain/CatalogEditor.cs", directory)
            elif project == "Consumer":
                shutil.copy(ROOT / "examples/ReflectionEditing/OrderEditor.cs", directory)
                shutil.copy(ROOT / "tests/EditingContracts/DeclaredValidation.cs", directory)
            output = "Library" if project != "Consumer" else "Exe"
            (directory / (project + ".csproj")).write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><RootNamespace Condition="'{project}' == 'Domain'">EditingDomain</RootNamespace><TargetFramework>net10.0</TargetFramework><OutputType>{output}</OutputType>
<Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><TreatWarningsAsErrors>true</TreatWarningsAsErrors>
</PropertyGroup><ItemGroup>{references}</ItemGroup></Project>""", encoding="utf-8")
        subprocess.run(["dotnet", "restore", "Consumer", "--source", feed], cwd=root, env=env, check=True)
        subprocess.run(["dotnet", "build", "Consumer", "--no-restore", "-c", "Release", "-m:1"],
                       cwd=root, env=env, check=True)
        subprocess.run(["dotnet", "Consumer/bin/Release/net10.0/Consumer.dll"], cwd=root, env=env, check=True)

        # Razor client consumes the packed library. Keep all Immutive packages on the local feed.
        ui = root / "Ui"
        ui.mkdir()
        shutil.copy(ROOT / "eng/EditingRender.cs", ui / "Program.cs")
        shutil.copy(ROOT / "site/Playground/GeneratedEditorDemo.razor", ui)
        (ui / "Ui.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk.Razor">
<PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup>
<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
<ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /><ProjectReference Include="../Domain/Domain.csproj" />
<PackageReference Include="Immutive.StructuralView.Blazor" Version="[{version}]" />
</ItemGroup></Project>""", encoding="utf-8")
        config = root / "NuGet.Config"
        config.write_text("""<configuration>
<packageSources><clear/><add key="local" value="feed"/><add key="public" value="https://api.nuget.org/v3/index.json"/></packageSources>
<packageSourceMapping>
  <packageSource key="local"><package pattern="Immutive.*"/></packageSource>
  <packageSource key="public"><package pattern="Microsoft.*"/><package pattern="System.*"/></packageSource>
</packageSourceMapping></configuration>""", encoding="utf-8")
        subprocess.run(["dotnet", "restore", "Ui", "--configfile", config], cwd=root, env=env, check=True)
        subprocess.run(["dotnet", "build", "Ui", "--no-restore", "-c", "Release", "-m:1"],
                       cwd=root, env=env, check=True)
        subprocess.run(["dotnet", "Ui/bin/Release/net10.0/Ui.dll", *sys.argv[1:]], cwd=root, env=env, check=True)


if __name__ == "__main__":
    verify()

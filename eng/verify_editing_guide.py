"""Run the two translations of the draft guide against the packed model."""
import re
import subprocess


def check_guide(repo, root, feed, env):
    def blocks(filename):
        text = (repo / "docs" / filename).read_text(encoding="utf-8")
        return re.findall(r"^```(csharp|text)\n(.*?)^```$", text, re.MULTILINE | re.DOTALL)

    example = blocks("editing.md")
    if not example or example != blocks("editing.ja.md"):
        raise RuntimeError("Keep the C# and output blocks in both editing guides identical")

    guide = root / "Guide"
    guide.mkdir()
    (guide / "Guide.csproj").write_text("""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
<Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><TreatWarningsAsErrors>true</TreatWarningsAsErrors>
</PropertyGroup><ItemGroup><ProjectReference Include="../Domain/Domain.csproj" /></ItemGroup></Project>""",
                                       encoding="utf-8")
    source = "".join(code for kind, code in example if kind == "csharp")
    expected = "".join(output for kind, output in example if kind == "text")
    (guide / "Program.cs").write_text(source, encoding="utf-8")
    subprocess.run(["dotnet", "restore", "Guide", "--source", feed], cwd=root, env=env, check=True)
    subprocess.run(["dotnet", "build", "Guide", "--no-restore", "-c", "Release", "-m:1"],
                   cwd=root, env=env, check=True)
    actual = subprocess.check_output(["dotnet", "Guide/bin/Release/net10.0/Guide.dll"],
                                     cwd=root, env=env, encoding="utf-8-sig")
    if not expected or actual != expected:
        raise RuntimeError(f"Editing guide output differs. Expected {expected!r}, received {actual!r}")

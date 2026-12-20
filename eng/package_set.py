"""Build the release set in dependency order and verify what one direct reference brings in."""
from hashlib import sha256
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from time import time_ns
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from verify_distribution import NAME, REPOSITORY, verify_terms

# This order also defines the lines of the checksum list and the NuGet push order.
VALIDATION = NAME + ".Validation"
EDITING = NAME + ".Editing"
BLAZOR = NAME + ".Blazor"
DEPENDENCIES = {
    NAME: (),
    VALIDATION: (NAME,),
    EDITING: (NAME, VALIDATION),
    BLAZOR: (EDITING, "Microsoft.AspNetCore.Components.Web"),
    NAME + ".WinForms": (EDITING,),
    NAME + ".Wpf": (EDITING,),
}


def release_digest(hashes):
    """Keep the file SHA-256 for historical Core releases. Use sha256sum lines for a set."""
    if len(hashes) == 1:
        return next(iter(hashes.values()))
    lines = "".join(f"{digest}  {name}\n" for name, digest in hashes.items())
    return sha256(lines.encode("ascii")).hexdigest()


def check_member(archive, name, version, commit):
    metadata = ET.fromstring(archive.read(name + ".nuspec"))
    verify_terms(metadata)
    repo = metadata.find(".//{*}repository")
    if (metadata.findtext(".//{*}id") != name or metadata.findtext(".//{*}version") != version
            or metadata.findtext(".//{*}authors") != "P-tan"
            or repo is None or repo.get("url") != REPOSITORY or repo.get("commit") != commit):
        raise ValueError(f"{name} の ID、版、作成者またはソースが一致しません。")
    dependencies = metadata.findall(".//{*}dependency")
    if (sorted(d.get("id") for d in dependencies) != sorted(DEPENDENCIES[name])
            or any(d.get("version") != version or "Analyzers" in d.get("exclude", "")
                   for d in dependencies if d.get("id") in DEPENDENCIES)):
        raise ValueError(f"{name} の依存関係が一致しません。")
    target = "net10.0-windows7.0" if name.endswith((".WinForms", ".Wpf")) else "net10.0"
    prefix = f"lib/{target}/{name}"
    for path in ("LICENSE", "README.md", prefix + ".dll"):
        archive.getinfo(path)
    doc = ET.fromstring(archive.read(prefix + ".xml"))
    if doc.findtext("assembly/name") != name or doc.find("members/member/summary") is None:
        raise ValueError(f"{name} の XML ドキュメントを確認してください。")
    if name == NAME:
        archive.getinfo(f"analyzers/dotnet/cs/{NAME}.Generator.dll")


def pack_set(source, feed, *, release_version=None):
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=source, text=True).strip()
    current = ET.parse(source / "Directory.Build.props").findtext("PropertyGroup/Version")
    # Keep local packages out of the published cache, even for different edits of the same commit.
    major, minor, _ = current.split(".")
    version = release_version or f"{major}.{int(minor)+1}.0-dev.g{commit[:8]}.{time_ns()}"
    hashes = {}
    # Preserve the standard Release output for subsequent byte-for-byte Core rebuild checks.
    with TemporaryDirectory() as folder:
        paths = [] if release_version else ["--artifacts-path", folder]
        for name in DEPENDENCIES:
            project = source / "src" / name.removeprefix("Immutive.")
            if not release_version or name != NAME:  # Core has already passed the release/AOT checks.
                subprocess.run(["dotnet", "pack", project, "-c", "Release", "-o", feed, "-m:1",
                                *paths, "-warnaserror", "-p:Version=" + version, "-p:PackageReadmeVersion=" + current],
                               cwd=source, check=True)
            package = feed / f"{name}.{version}.nupkg"
            with ZipFile(package) as archive:
                check_member(archive, name, version, commit)
            hashes[package.name] = sha256(package.read_bytes()).hexdigest()
    if set(p.name for p in feed.iterdir()) != hashes.keys():
        raise ValueError("配布フォルダーの構成が一致しません。")
    return version, hashes


def verify_hashes(feed, hashes):
    if hashes != {p.name: sha256(p.read_bytes()).hexdigest() for p in feed.iterdir()}:
        raise ValueError("検証中に配布物が変わりました。")


def ui_config(root):
    config = root / "NuGet.Config"
    config.write_text("""<configuration>
<packageSources><clear/><add key="local" value="feed"/><add key="public" value="https://api.nuget.org/v3/index.json"/></packageSources>
<packageSourceMapping>
  <packageSource key="local"><package pattern="Immutive.*"/></packageSource>
  <packageSource key="public"><package pattern="Microsoft.*"/><package pattern="System.*"/></packageSource>
</packageSourceMapping></configuration>""", encoding="utf-8")
    return config


def consume_set(feed, version):
    from verify_editing import verify as editing
    from verify_desktop import verify as desktop

    editing(feed, version)
    desktop(feed, version)


def check_packages(root, feed):
    feed.mkdir(parents=True, exist_ok=False)
    version, hashes = pack_set(root, feed)
    consume_set(feed, version)
    verify_hashes(feed, hashes)
    print(f"{len(hashes)} packages {version} in {feed}")


if __name__ == "__main__":
    # Run consumers from the release tag, including the guide and schema used by that tag.
    import sys
    consume_set(Path(sys.argv[1]), sys.argv[2])

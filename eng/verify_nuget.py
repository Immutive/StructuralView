"""Read-only checks for the release selected for NuGet.org and its repository-signed copy."""
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory
from urllib.error import HTTPError
from urllib.request import urlopen
from xml.etree import ElementTree as ET
from zipfile import BadZipFile, ZipFile

from package_set import DEPENDENCIES, check_member, release_digest
from verify_distribution import NAME, REPOSITORY, verify_terms
from verify_usage import GUIDE, NUGET_ORG, QUICK, SKILL, sdks, try_guide

GITHUB_API = "https://api.github.com/repos/Immutive/StructuralView"
NUGET = "https://api.nuget.org"
SIGNATURE = ".signature.p7s"


def download(url):
    with urlopen(url, timeout=45) as response:
        return response.read()


def check_metadata(release, version, commit, digest, names=(NAME,)):
    tag = "v" + version
    if (release.get("tag_name") != tag or release.get("target_commitish") != commit
            or release.get("draft") is not False or release.get("prerelease") is not False
            or not release.get("published_at") or release.get("html_url") != f"{REPOSITORY}/releases/tag/{tag}"):
        raise ValueError("GitHub の公開状態、タグまたは対象コミットが一致しません。")
    notes = re.findall(r"^\*\*SHA-256\*\*\s+`([0-9a-f]{64})`\s*$",
                       release.get("body") or "", re.MULTILINE)
    assets = release.get("assets", [])
    if notes != [digest] or len(assets) != len(names):
        raise ValueError("リリースノートの SHA-256 または添付数が一致しません。")
    downloads = {}
    hashes = {}
    for name in names:
        filename = f"{name}.{version}.nupkg"
        url = f"{REPOSITORY}/releases/download/{tag}/{filename}"
        asset = next((a for a in assets if a.get("name") == filename), {})
        if (asset.get("browser_download_url") != url or asset.get("state") != "uploaded"
                or not re.fullmatch("sha256:[a-f0-9]{64}", asset.get("digest") or "")):
            raise ValueError("添付ファイルの名前、URL、状態または SHA-256 が一致しません。")
        hashes[filename] = asset["digest"].removeprefix("sha256:")
        downloads[name] = url, hashes[filename]
    if release_digest(hashes) != digest:
        raise ValueError("添付ファイルの SHA-256 が一致しません。")
    return downloads


def contents(archive, *, signed):
    paths = archive.namelist()
    if len(set(p.casefold() for p in paths)) != len(paths) or (SIGNATURE in paths) != signed:
        raise ValueError("重複したファイルまたは想定と異なる署名の有無を検出しました。")
    return {path: sha256(archive.read(path)).digest() for path in paths if path != SIGNATURE}


def check_package(data, version, commit, digest, member=None):
    if sha256(data).hexdigest() != digest:
        raise ValueError("ダウンロードしたファイルの SHA-256 が一致しません。")
    with ZipFile(BytesIO(data)) as archive:
        if member:
            check_member(archive, member, version, commit)
            return contents(archive, signed=False)
        metadata = ET.fromstring(archive.read(NAME + ".nuspec"))
        verify_terms(metadata)
        repo = metadata.find(".//{*}repository")
        if (metadata.findtext(".//{*}id") != NAME or metadata.findtext(".//{*}version") != version
                or repo is None or repo.get("url") != REPOSITORY or repo.get("commit") != commit
                or metadata.findall(".//{*}dependency")):
            raise ValueError("パッケージ ID、版、依存関係またはソースが一致しません。")
        return contents(archive, signed=False)


def verify_signature(package):
    # Only accept a signing certificate published by NuGet.org. Require the SDK to verify the signature.
    policy = json.loads(download(NUGET + "/v3-index/repository-signatures/5.0.0/index.json"))
    certificates = [item["fingerprints"]["2.16.840.1.101.3.4.2.1"] for item in policy["signingCertificates"]]
    if not certificates or not all(re.fullmatch(r"[a-fA-F0-9]{64}", value) for value in certificates):
        raise ValueError("NuGet.org のリポジトリ署名証明書を確認できません。")
    args = [arg for value in certificates for arg in ("--certificate-fingerprint", value)]
    try:
        report = subprocess.run(["dotnet", "nuget", "verify", package, "--all", *args,
                                 "--force-english-output", "--verbosity", "detailed"],
                                stdout=subprocess.PIPE, text=True, check=True).stdout
    except subprocess.CalledProcessError as error:
        print(error.stdout or "", flush=True)
        raise
    # The signed owner is the publishing account. The nuspec authors field is supplied by the build.
    fields = ("Signature type:", "Service index:", "Owners:")
    if [line for line in report.splitlines() if line.startswith(fields)] != [
            "Signature type: Repository", f"Service index: {NUGET_ORG}", "Owners: Immutive"]:
        raise ValueError("NuGet.org のリポジトリ署名と所有者 Immutive を確認できません。")
    print("NuGet.org のリポジトリ署名と公開時の所有者 Immutive を確認しました。", flush=True)


def check_published(root, version, expected, name=NAME, *, preflight=False, commit=None):
    with TemporaryDirectory() as folder:
        package = Path(folder) / f"{name}.{version}.nupkg"
        url = f"{NUGET}/v3-flatcontainer/{name.lower()}/{version}/{package.name.lower()}"
        try:
            package.write_bytes(download(url))
        except HTTPError as error:
            # Only a missing package may be queued. A policy or verification error must stop the set.
            if preflight and error.code == 404:
                return False
            raise
        verify_signature(package)
        with ZipFile(package) as archive:
            if contents(archive, signed=True) != expected:
                raise ValueError("署名以外に GitHub と NuGet.org の配布内容が異なる箇所があります。")
        if preflight or name != NAME:
            return True
        current = ET.parse(root / "Directory.Build.props").findtext("PropertyGroup/Version")
        source, guides = root, (QUICK, GUIDE, SKILL)
        if current != version:
            # The current install command can pin a different package. Read the verified commit only.
            if not commit:
                raise ValueError("旧版の入門を照合するには配布元のコミットが必要です。")
            path = subprocess.check_output(["git", "ls-tree", "--name-only", commit, "--", QUICK],
                                           cwd=root, text=True).strip()
            if not path:
                print(f"{version} には入門がないため、署名と配布内容を照合しました。")
                return True
            source, guides = Path(folder) / "release", (QUICK,)
            (source / QUICK).parent.mkdir(parents=True)
            (source / QUICK).write_bytes(subprocess.check_output(["git", "show", f"{commit}:{QUICK}"], cwd=root))
        for sdk in sdks():
            for guide in guides:
                try_guide(package, source, version, sdk, guide, online=True)
        return True


def check_nuget(root, version, digest, published, pending=None):
    if not re.fullmatch(r"(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}", version):
        raise ValueError("正式版の版番号を指定してください。")
    if not re.fullmatch(r"[a-fA-F0-9]{64}", digest):
        raise ValueError("配布時の SHA-256 を指定してください。")
    digest = digest.lower()
    commit = subprocess.check_output(
        ["git", "rev-parse", "--verify", f"refs/tags/v{version}^{{commit}}"], cwd=root, text=True).strip()
    subprocess.run(["git", "merge-base", "--is-ancestor", commit, "HEAD"], cwd=root, check=True)
    release = json.loads(download(f"{GITHUB_API}/releases/tags/v{version}"))
    # Select the contract from the reviewed tag, never from the number of uploaded assets.
    marker = "eng/package_set.py"
    has_set = subprocess.check_output(["git", "ls-tree", "--name-only", commit, "--", marker],
                                      cwd=root, text=True).strip() == marker
    downloads = check_metadata(release, version, commit, digest, DEPENDENCIES if has_set else (NAME,))
    queue = []
    try:
        for name, (url, checksum) in downloads.items():
            expected = check_package(download(url), version, commit, checksum, name if has_set else None)
            print(f"{name} {version}  Git {commit}  SHA-256 {checksum}", flush=True)
            if published:
                check_published(root, version, expected, name, commit=commit)
            elif pending is not None and not check_published(root, version, expected, name, preflight=True):
                queue.append(f"{name} {checksum}\n")
        if pending is not None:
            pending.write_text("".join(queue), encoding="ascii")
    except (BadZipFile, KeyError, ET.ParseError) as error:
        raise ValueError(f"配布物または署名情報が不正です。{error}") from error

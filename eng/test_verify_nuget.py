"""NuGet.org publication checks use local inputs in CI. Never issue credentials here."""
from contextlib import redirect_stdout
from hashlib import sha256
from io import BytesIO, StringIO
import json
from pathlib import Path
from shutil import which
from subprocess import CalledProcessError, run
import sys
from tempfile import TemporaryDirectory
from textwrap import dedent
from unittest import TestCase, skipUnless
from unittest.mock import patch
from zipfile import ZipFile

import dev
import verify_nuget as nuget
from verify_distribution import COPYRIGHT, NAME, REPOSITORY
from verify_usage import NUGET_ORG, check_restore, installation_commands


class NuGetTests(TestCase):
    version = "1.2.3"
    commit = "a" * 64

    def package(self, *, signed=False, payload=b"library", extra=None, version=None, commit=None):
        data = BytesIO()
        with ZipFile(data, "w") as archive:
            archive.writestr(NAME + ".nuspec", f"""<package><metadata>
                <id>{NAME}</id><version>{version or self.version}</version>
                <license type="expression">MIT</license><copyright>{COPYRIGHT}</copyright>
                <repository url="{REPOSITORY}" commit="{commit or self.commit}" />
                </metadata></package>""")
            archive.writestr("lib/net10.0/library.dll", payload)
            if signed:
                archive.writestr(nuget.SIGNATURE, b"test signature")
            if extra:
                archive.writestr(extra, b"extra")
        return data.getvalue()

    def setUp(self):
        self.data = self.package()
        self.digest = sha256(self.data).hexdigest()
        tag = f"v{self.version}"
        name = f"{NAME}.{self.version}.nupkg"
        self.url = f"{REPOSITORY}/releases/download/{tag}/{name}"
        self.asset = dict(browser_download_url=self.url, name=name, state="uploaded", digest="sha256:" + self.digest)
        self.release = dict(tag_name=tag, target_commitish=self.commit, published_at="2026-12-01T00:00:00Z",
                            draft=False, prerelease=False, html_url=f"{REPOSITORY}/releases/tag/{tag}",
                            body=f"**SHA-256** `{self.digest}`\r\n", assets=[self.asset])

    def package_set(self, *, mixed=False):
        assets = []
        packages = {}
        hashes = {}
        for name, dependencies in nuget.DEPENDENCIES.items():
            buf = BytesIO()
            with ZipFile(buf, "w") as archive:
                version = "1.2.0" if mixed else self.version
                refs = "".join(f'<dependency id="{dep}" version="{version}" />' for dep in dependencies)
                archive.writestr(name + ".nuspec", f"""<package><metadata>
                    <id>{name}</id><version>{self.version}</version><authors>P-tan</authors>
                    <license type="expression">MIT</license><copyright>{COPYRIGHT}</copyright>
                    <repository url="{REPOSITORY}" commit="{self.commit}" />
                    <dependencies>{refs}</dependencies></metadata></package>""")
                target = "net10.0-windows7.0" if name.endswith((".WinForms", ".Wpf")) else "net10.0"
                prefix = f"lib/{target}/{name}"
                for file in ("LICENSE", "README.md", prefix + ".dll"):
                    archive.writestr(file, b"data")
                archive.writestr(prefix + ".xml", f"""<doc><assembly><name>{name}</name></assembly>
                    <members><member><summary>Text</summary></member></members></doc>""")
                if name == NAME:
                    archive.writestr(f"analyzers/dotnet/cs/{NAME}.Generator.dll", b"generator")
            filename = f"{name}.{self.version}.nupkg"
            url = f"{REPOSITORY}/releases/download/v{self.version}/{filename}"
            packages[url] = buf.getvalue()
            hashes[filename] = sha256(buf.getvalue()).hexdigest()
            assets.append(dict(browser_download_url=url, name=filename, state="uploaded",
                               digest="sha256:" + hashes[filename]))
        digest = sha256("".join(f"{h}  {f}\n" for f, h in hashes.items()).encode()).hexdigest()
        release = dict(self.release, assets=assets[::-1], body=f"**SHA-256** `{digest}`")
        return release, packages, digest

    def test_set_requires_every_file_and_matching_dependency_versions(self):
        release, _, digest = self.package_set()
        for assets in (release["assets"][:-1], release["assets"][1:] * 2, [self.asset],
                       [self.asset, *release["assets"][1:]]):
            with self.assertRaises(ValueError):
                nuget.check_metadata(dict(release, assets=assets), self.version, self.commit, digest, nuget.DEPENDENCIES)
        release, packages, digest = self.package_set(mixed=True)
        downloads = nuget.check_metadata(release, self.version, self.commit, digest, nuget.DEPENDENCIES)
        name = NAME + ".Validation"
        url, checksum = downloads[name]
        with self.assertRaisesRegex(ValueError, "依存関係"):
            nuget.check_package(packages[url], self.version, self.commit, checksum, name)

    def test_retry_queues_only_missing_members_in_dependency_order(self):
        release, packages, digest = self.package_set()

        def download(url):
            if url.startswith(nuget.GITHUB_API):
                return json.dumps(release)
            if url.startswith(nuget.NUGET):
                if url.endswith(f"/{NAME.lower()}.{self.version}.nupkg"):
                    data = BytesIO(packages[self.url])
                    with ZipFile(data, "a") as archive:
                        archive.writestr(nuget.SIGNATURE, b"test signature")
                    return data.getvalue()
                raise nuget.HTTPError(url, 404, "not found", None, None)
            return packages[url]

        with TemporaryDirectory() as folder, redirect_stdout(StringIO()), \
                patch("verify_nuget.download", side_effect=download), patch("subprocess.run"), \
                patch("subprocess.check_output", side_effect=[self.commit, "eng/package_set.py"] * 2), \
                patch("verify_nuget.verify_signature") as signature:
            root = Path(folder)
            pending = root / "pending"
            signature.side_effect = ValueError("wrong owner")
            with self.assertRaisesRegex(ValueError, "wrong owner"):
                nuget.check_nuget(root, self.version, digest, False, pending)
            self.assertFalse(pending.exists())
            signature.side_effect = None
            nuget.check_nuget(root, self.version, digest, False, pending)
            queued = pending.read_text().splitlines()
            self.assertEqual([line.split()[0] for line in queued], list(nuget.DEPENDENCIES)[1:])
            self.assertEqual([line.split()[1] for line in queued],
                             [asset["digest"][7:] for asset in release["assets"][::-1][1:]])

    def test_retry_stops_for_registry_errors(self):
        with patch("verify_nuget.download", side_effect=nuget.HTTPError("url", 503, "unavailable", None, None)):
            with self.assertRaises(nuget.HTTPError):
                nuget.check_published(Path.cwd(), self.version, {}, preflight=True)

    def test_preflight_does_not_contact_nuget_or_publish(self):
        with patch("verify_nuget.download", side_effect=[json.dumps(self.release), self.data]) as get, \
                patch("subprocess.check_output", return_value=self.commit), patch("subprocess.run") as run, \
                patch("verify_nuget.check_published") as published:
            with redirect_stdout(StringIO()):
                dev.main(["check", "nuget", self.version, "--sha256", self.digest])
            self.assertEqual([call.args[0] for call in get.call_args_list],
                             [f"{nuget.GITHUB_API}/releases/tags/v{self.version}", self.url])
            self.assertEqual(run.call_count, 1)
            self.assertEqual(run.call_args.args[0][:3], ["git", "merge-base", "--is-ancestor"])
            published.assert_not_called()

    def test_fail_before_git_or_network_for_invalid_input(self):
        with patch("subprocess.check_output") as git, patch("verify_nuget.download") as get:
            for version, digest in [("1.2.3-rc", self.digest), ("01.2.3", self.digest),
                                    ("1.2.3/other", self.digest), (self.version, "f" * 63)]:
                with self.assertRaises(ValueError):
                    nuget.check_nuget(Path.cwd(), version, digest, False)
            git.assert_not_called()
            get.assert_not_called()

    def test_reject_draft_tag_reset_wrong_commit_and_asset_replacement(self):
        for key, bad in dict(tag_name="untagged-0123", target_commitish="main", published_at=None,
                             draft=True, prerelease=True, body="", assets=[self.asset, self.asset]).items():
            with self.subTest(key=key), self.assertRaises(ValueError):
                nuget.check_metadata({**self.release, key: bad}, self.version, self.commit, self.digest)
        for key, bad in dict(browser_download_url="https://example.com", name="other.nupkg", state="new",
                             digest="sha256:" + "0" * 64).items():
            with self.subTest(key=key), self.assertRaises(ValueError):
                nuget.check_metadata(dict(self.release, assets=[{**self.asset, key: bad}]),
                                     self.version, self.commit, self.digest)

    def test_hash_alone_does_not_prove_the_package_identity(self):
        with self.assertRaises(ValueError):
            nuget.check_package(self.data, self.version, self.commit, "f" * 64)
        for data in (self.package(version="1.2.4"), self.package(commit="b" * 64),
                     self.package(signed=True), self.package(extra="lib/net10.0/Library.dll")):
            with self.assertRaises(ValueError):
                nuget.check_package(data, self.version, self.commit, sha256(data).hexdigest())

    def test_verified_signature_must_name_the_publisher_and_repository(self):
        certificate = {"fingerprints": {"2.16.840.1.101.3.4.2.1": "a" * 64}}
        policy = json.dumps({"signingCertificates": [certificate]})
        valid = f"Signature type: Repository\nService index: {NUGET_ORG}\nOwners: Immutive\n"
        with patch("verify_nuget.download", return_value=policy), patch("subprocess.run") as run:
            run.return_value.stdout = valid
            nuget.verify_signature(Path("test.nupkg"))
            self.assertTrue(run.call_args.kwargs["check"])
            self.assertIn("a" * 64, run.call_args.args[0])
            for report in ("", valid.replace("Immutive", "other"), valid.replace("Immutive", "Immutive, other"),
                           valid.replace("Repository", "Author"), valid.replace(NUGET_ORG, "https://example.org"),
                           valid + "Owners: other\n"):
                run.return_value.stdout = report
                with self.subTest(report=report), self.assertRaisesRegex(ValueError, "Immutive"):
                    nuget.verify_signature(Path("test.nupkg"))

    def test_only_the_repository_signature_may_change(self):
        expected = nuget.check_package(self.data, self.version, self.commit, self.digest)
        with patch("verify_nuget.download") as get, patch("verify_nuget.verify_signature") as verify, \
                patch("verify_nuget.sdks", return_value=["10.0.405", "11.0.101"]), \
                patch("verify_nuget.try_guide") as guide:
            for data in (self.data, self.package(signed=True, payload=b"changed"),
                         self.package(signed=True, extra="extra")):
                get.return_value = data
                with self.assertRaises(ValueError):
                    nuget.check_published(Path.cwd(), self.version, expected)
            get.return_value = self.package(signed=True)
            verify.side_effect = CalledProcessError(1, "dotnet nuget verify")
            with self.assertRaises(CalledProcessError):
                nuget.check_published(Path.cwd(), self.version, expected)
            guide.assert_not_called()
            verify.side_effect = None
            with TemporaryDirectory() as folder:
                root = Path(folder)
                for version, docs in [(self.version, [nuget.QUICK, nuget.GUIDE, nuget.SKILL]),
                                      ("1.3.0-alpha.1", [nuget.QUICK])]:
                    (root / "Directory.Build.props").write_text(
                        f"<Project><PropertyGroup><Version>{version}</Version></PropertyGroup></Project>")
                    guide.reset_mock()
                    with patch("subprocess.check_output", side_effect=[nuget.QUICK, b"tagged guide"]) as git:
                        nuget.check_published(root, self.version, expected, commit=self.commit)
                        if version == self.version:
                            git.assert_not_called()
                        else:
                            self.assertEqual(git.call_args.args[0], ["git", "show", f"{self.commit}:{nuget.QUICK}"])
                            self.assertNotEqual(guide.call_args.args[1], root)
                    self.assertEqual([c.args[3:5] for c in guide.call_args_list],
                                     [(sdk, doc) for sdk in ("10.0.405", "11.0.101") for doc in docs])
                    self.assertTrue(all(c.kwargs["online"] for c in guide.call_args_list))
                guide.reset_mock()
                with patch("subprocess.check_output", return_value=""):
                    self.assertTrue(nuget.check_published(root, self.version, expected, commit=self.commit))
                guide.assert_not_called()
            self.assertTrue(get.call_args.args[0].endswith("/immutive.structuralview.1.2.3.nupkg"))

    def test_guides_switch_only_the_expected_source_and_keep_the_old_release_working(self):
        command = "dotnet restore Review --source {} --no-http-cache\n"
        for source in (NUGET_ORG, "./packages"):
            self.assertEqual(installation_commands(command.format(source), online=False), command.format("./packages"))
            self.assertEqual(installation_commands(command.format(source), online=True), command.format(NUGET_ORG))
        for script in ("dotnet restore", command.format("https://example.org"), command.format(" " + NUGET_ORG),
                       command.format(NUGET_ORG + ".bak"),
                       command.format("./packages") + command.format(NUGET_ORG)):
            with self.subTest(script=script), self.assertRaisesRegex(RuntimeError, "取得元"):
                installation_commands(script, online=False)

    def test_online_restore_rejects_local_fallback_and_a_different_package(self):
        with TemporaryDirectory() as folder:
            root = Path(folder).resolve()
            package = root / f"{NAME}.{self.version}.nupkg"
            package.write_bytes(b"from NuGet.org")
            restored = root / "cache" / NAME.lower() / self.version / package.name.lower()
            restored.parent.mkdir(parents=True)
            restored.write_bytes(package.read_bytes())
            file = root / "client/obj/project.assets.json"
            file.parent.mkdir(parents=True)
            sources = {NUGET_ORG: {}}
            assets = {"project": {"restore": {"sources": sources}}, "packageFolders": {str(root / "cache"): {}},
                      "libraries": {f"{NAME}/{self.version}": {"type": "package"}}}
            file.write_text(json.dumps(assets))
            check_restore(root, "client", self.version, package, online=True)
            with self.assertRaises(RuntimeError):
                check_restore(root, "client", self.version, package)
            restored.write_bytes(b"stale")
            with self.assertRaises(RuntimeError):
                check_restore(root, "client", self.version, package, online=True)
            restored.write_bytes(package.read_bytes())
            sources[str(root / "packages")] = {}
            file.write_text(json.dumps(assets))
            with self.assertRaises(RuntimeError):
                check_restore(root, "client", self.version, package, online=True)

    @skipUnless(sys.platform.startswith("linux") and which("bash") and which("jq"), "Pages uses bash and jq on Linux")
    def test_pages_waits_for_the_exact_quick_start_version(self):
        workflow = (dev.ROOT / ".github/workflows/pages.yml").read_text(encoding="utf-8")
        start = workflow.index('          index="$RUNNER_TEMP/structuralview-versions.json"')
        stop = workflow.index('          echo "run_id=$id"', start)
        # Exercise the actual publication decision without contacting the registry or deploying anything.
        script = """set -euo pipefail
RUNNER_TEMP=$1
version=$2
status_code=$3
payload=$4
names=(Immutive.StructuralView Immutive.StructuralView.Editing)
base=release
assets=$(printf 'release/%s.'"$version"'.nupkg\\n' "${names[@]}")
curl() {
  if [[ "$name" == Immutive.StructuralView ]]; then
    printf '{"versions":["%s"]}' "$version" > "$index"
    printf 200
    return
  fi
  printf '%s' "$payload" > "$index"
  printf '%s' "$status_code"
}
""" + dedent(workflow[start:stop]) + "echo DEPLOY\n"
        with TemporaryDirectory() as folder:
            for status, payload, expected in [
                (404, "", "skip"), (200, '{"versions":["1.2.3-rc","11.2.3"]}', "skip"),
                (200, '{"versions":["1.2.3","1.2.4"]}', "deploy"), (503, "", "fail"),
                (200, "{}", "fail"), (200, "invalid", "fail"),
            ]:
                result = run(["bash", "-c", script, "check", folder, self.version, str(status), payload],
                             capture_output=True, text=True)
                actual = "fail" if result.returncode else "deploy" if "DEPLOY" in result.stdout else "skip"
                with self.subTest(status=status, payload=payload):
                    self.assertEqual(actual, expected, result.stderr)

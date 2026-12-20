# Verify a package against its source

[日本語](distribution.ja.md) · [All guides](README.md)

The Core package `Immutive.StructuralView` includes the .NET 10 runtime DLL and XML documentation, the source generator DLL, README, LICENSE and NuGet metadata. The generator uses Microsoft.CodeAnalysis.CSharp 4.14.0 at build time with `PrivateAssets="all"`. The package omits Roslyn DLLs and sources and needs no additional runtime packages. When build dependencies or package contents change, review redistribution terms and required notices again.

Run the [verification steps](verification.md) from a Git checkout. The [package checker](../eng/verify_distribution.py) opens the actual nupkg.

- It checks the list of files, duplicate entries, package ID and version, author, repository, commit and dependencies. It compares both DLLs and the XML documentation byte for byte with the build output.
- Both DLLs contain a portable PDB. The [symbol reader](../eng/SourceLink/Program.cs) checks its identifier against CodeView and verifies the checksums of the embedded generated sources.
- The checker compares the packaged README with its [source template](../src/StructuralView/README.md).

## Try a local development build

The v0.4.0 release contains Core alone. To try validation, editing and UI support in development, run this command at the repository root. Choose a directory that does not exist yet.

```sh
python eng/dev.py check packages --output artifacts/packages
```

The [package checks](../eng/package_set.py) build six files with one prerelease version in dependency order. Core comes first, followed by `Validation`, `Editing`, `Blazor`, `WinForms` and `Wpf`. They check dependencies, XML documentation and source commit and compile generated code with each package as the only direct reference. Running the desktop UI checks requires Windows.

Reference `Immutive.StructuralView.Validation` to validate a model or `Immutive.StructuralView.Editing` to edit it. In the UI project, reference the corresponding adapter. Add the output directory as a NuGet source and use the version printed at the end of the command throughout the application. Core and the generator arrive through dependencies. Microsoft packages for Blazor or Windows are available from NuGet.org.

## Debug the version you installed

Version 0.4.0 embeds the debug symbols for both the library and the source generator. Enable Source Link in your debugger. If your IDE skips external code, allow stepping into library code. The debugger can fetch the source from GitHub at the recorded commit. Generated files are in the embedded PDB. You do not need a separate symbol package. Local paths are normalized to `/_/src/`, and the CodeView entry contains only the PDB file name.

To inspect a downloaded package, check out its tag and run the following command from the repository root. Place the file in `packages` first.

```sh
python3 eng/verify_source_link.py packages/Immutive.StructuralView.0.4.0.nupkg --online
```

The [Source Link check](../eng/verify_source_link.py) compares the document paths and SHA-256 checksums in each PDB with that commit in Git. The `--online` option also retrieves each referenced source from GitHub and checks its bytes. Standard CI runs the local comparison. The release workflow runs both checks before uploading the package.

## Follow links from the package

A NuGet client can display the README without a checkout. The package therefore uses absolute HTTPS links for both languages. For example, [the build](../src/StructuralView/StructuralView.csproj) replaces `/blob/main/` in the template with the commit recorded in the package. The English guide index ends in `docs/README.md` and the Japanese index in `docs/README.ja.md`. Both open the documentation for that build, even after the default branch changes.

GitHub Pages follows verified changes on `main`. The current quick start targets **v0.4.0**. Check the version on each page. If development has moved ahead, use the package's pinned links for your release.

The [installation checks](../eng/verify_usage.py) verify both online index URLs and check each versioned link against the matching checkout, including its language. A relative link, a link to `main` or a missing file fails verification. The check runs locally without contacting GitHub.

## Check a downloaded file

Download the nupkg from [GitHub Releases](https://github.com/Immutive/StructuralView/releases/tag/v0.4.0). Run this command in the download directory, then compare the digest with the SHA-256 in the release notes.

```sh
sha256sum Immutive.StructuralView.0.4.0.nupkg
```

The SHA-256 in the release notes applies to the original GitHub download. NuGet.org adds a repository signature when it publishes a package, so the complete file hash changes. For packages available on NuGet.org, [verify the signature and compare the contents](../eng/README.md#publish-an-existing-release-to-nugetorg). Every file except `.signature.p7s` must match the GitHub download.

In PowerShell, use `Get-FileHash Immutive.StructuralView.0.4.0.nupkg -Algorithm SHA256`. Compare only with the v0.4.0 release notes.

### Verify the v0.2.0 baseline

For the older v0.2.0 package, the SHA-256 is `96a6d5c433bd4abaaf5b0a4dd6de838d0f48762baecba1fa4885612547c59dae`. Compare the result with the [value used by CI](../.github/workflows/verify.yml).

## Check the license

The runtime and generator in this version use the [MIT License](../LICENSE) with the notice `Copyright (c) 2026 Immutive`. Include the copyright and permission notices when distributing copies or substantial portions of the software. The package includes the complete text at its root.

The [package project](../src/StructuralView/StructuralView.csproj) sets the license expression to `MIT`. The [shared build settings](../Directory.Build.props) specify the copyright notice. Verification checks both values in the package metadata and compares the bundled `LICENSE` byte for byte with the original in the repository. The published v0.2.0 package has no license declaration. See the [license decision](https://github.com/Immutive/StructuralView/issues/70).

## Before distribution

Check the README, XML and sample identifiers for personal information.

Once the candidate is ready, compare it with the [latest benchmark record](../benchmarks/README.md#comparisons-with-other-implementations) to see whether the measured behavior has changed. When you need new measurements, follow the [manual procedure](../benchmarks/Competitors/README.md) and link the results from the release record. The distribution workflow skips competitor benchmarks.

## Build a candidate from a tag

The [distribution workflow](../.github/workflows/release-package.yml) requires release approval, an existing tag pointing at a verified commit and an empty draft release with the same tag. Tags follow the form `v` plus three dot-separated integers, such as `v0.4.0`. The workflow rejects development suffixes such as `-alpha.1`. Set the draft’s `target_commitish` to the full commit SHA referenced by the tag.

1. The [packaging script](../eng/pack.py) checks the clean working tree, tagged commit, package version and metadata. It builds each package once.
2. Separate applications consume the Core file on .NET 10, .NET 11 and Linux x64 Native AOT. The script checks their results and verifies that the package SHA-256 stays the same throughout testing.
3. The workflow rechecks the remote tag and draft, then attaches all checked files and compares them with a fresh download. It never overwrites an asset. Find the SHA-256 in the workflow summary.
4. Publication is a separate decision. After publication, download the file and compare its SHA-256 with the recorded digest.

Tags with six packages also run the local installation checks. Copy the `**SHA-256**` line from the workflow summary to the release notes. It hashes the checksum list in the dependency order above. Each line has a lowercase SHA-256, two spaces, the filename and an LF. For historical tags such as v0.4.0 use the Core file digest. If an upload is interrupted, inspect the draft and retry from an empty draft.

Use the following steps with the Core file and its individual SHA-256. Check out the tag with its Git history and build in Release mode. Run the second command once for the draft and again for a fresh download after publication. Set `PACKAGE` to the downloaded file path and `SHA256` to the digest from the packaging workflow. The check runs offline against the tag, build output, embedded Source Link data and README links.

```sh
dotnet build src/StructuralView -c Release
python eng/dev.py check release "$PACKAGE" --sha256 "$SHA256"
```

To migrate an application after verifying the package, [start with your installed version](compatibility.md).

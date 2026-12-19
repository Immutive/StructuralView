# Verify StructuralView

[日本語](verification.ja.md) · [All guides](README.md)

To try the package in an app, start with the [new app guide](package-usage.md). The steps here cover verification from source. Check out the repository with Git and run [standard verification](#standard-verification).

| Goal | What to run and what to check |
|---|---|
| Try the package | Run [the quick start](quick-start.md) with one SDK. Verify two changes in both languages. |
| Reproduce a CI result | Use the same commit, OS and runtimes. [Run the repository checks](#standard-verification) on both targets. |
| Evaluate a release candidate | Check the [package contents](distribution.md), [additional evidence](assurance.md) and published app on your own target. |

## Match tests to use cases

For each project and target framework, `python3 eng/verify.py` compares the [use case list](use-cases.md) with the numbers and source files reported by the tests. A gap or duplicate in the list, missing example or skipped use case fails the check. The cross-assembly example runs after packaging.

To add a use case, append the next number. Call `UseCase.Verified(number)` at the point where the test has checked the input, operation and expected result. Link to that file from the list. Raise `MIN_CASES` in [verify_cases.py](../eng/verify_cases.py) to the new count and add the number to [public types and use cases](public-types.md). The checker verifies that every public type from the current package appears exactly once in the mapping and each number has a runnable example. Use the [review checklist](../AGENTS.md) to assess branch coverage, the validity of expectations and any requirements missing from the list.

Each change to a public API must include a Playground example of the intended task. CI checks the published C# against the runtime declarations and matches executed source lines to calls. It verifies all 99 inputs against approved results and drives every example at two inputs in both languages. Follow the [update procedure](../site/README.md) to review changes. Keep the [numbered cases](../site/Scenarios/Samples.cs) and [workflows](workflows.md) aligned with the [public API guide](public-types.md). [Compiled references](../eng/ApiUsage/README.md) help investigate indirect use. The review still needs to establish whether the example is representative and easy to follow.

## Environments and test counts

The log reports counts and targets after execution. Standard checks run on Windows and Linux with stable .NET 10 and 11 SDKs. The package targets `net10.0`. The examples use C# 14. Native AOT checks cover generated and handwritten definitions on Linux x64. They do not cover reflection or establish support for other operating systems or architectures.

| Check | .NET 10 | .NET 11 |
|---|---|---|
| Console test projects | 14 | 14 |
| Complete guide programs in separate apps | 18 | 18 |
| Public type inventory from the package | 1 app | 1 app |
| Translations in a separate assembly | 1 app | 1 app |
| Order, tree and composition examples using the package | 3 | 3 |
| First use in an empty directory | 2 procedures with SDK 10 | 2 procedures with SDK 11 |

The standard build uses SDK 11. Both runtimes consume the same `net10.0` library. The [target matrix](../eng/verify_matrix.py) is checked against the test project declarations and the `runtimeconfig.json` for each DLL. Only patch roll-forward is allowed to keep the test on the requested runtime version. A separate package consumer check runs the generator with SDK 10.

English guides use `.md` and Japanese guides use `.ja.md`. Keep each pair side by side and link the two versions at the top. Use relative links within the repository so readers stay on the same branch or tag. Apply the same convention to figures (`.svg` and `.ja.svg`). The [packaged README](distribution.md#follow-links-from-the-package) uses absolute URLs.

The [documentation checks](../eng/verify_docs.py) validate Markdown relative links and heading fragments. Each language's README must lead to every page under `docs` in that language without using a language switch. Link checks skip external URLs and code fences. The checks also verify that translations exist, link to each other, refer to the same guides and samples, and contain matching commands and examples. Reviewers still need to check that both languages convey the same meaning.

The [overview and installation guide](overview.md) supplies the order example for GitHub Pages and offline reading. The checks compare its installation command with the repository README, its code and output with [OrderReview](../examples/OrderReview/Program.cs) and its number formats with [OrderExample](../tests/OrderExample/Program.cs).

The verifier extracts each `Program.cs` from the guides to [type rules and custom states](type-rules.md), [bulk calculations](bulk-pricing.md), [stable IDs](stable-ids.md), [selection components](selection-parts.md), [generated code](generated-shapes.md), [product code filters](filters.md), [display and translation](display-defaults.md), [tables](rendering.md) and [selecting amounts from arrays](sequences.md). It compares the code and expected output in Japanese and English, then runs each shared program once per runtime in its own project referencing only the newly built package. It checks the output against the expected result.
The checks also run the standalone programs for [copying editable inputs](overview.md#take-snapshots-of-editable-data) and [choosing columns at runtime](selection.md#let-users-choose-fields-at-runtime).

The [order client](../eng/package-resources/ResourceClient/Program.cs) references a DLL containing the [shipping model](../eng/package-resources/ShippingModels/Shipping.cs) and translations. Only the model assembly has default translations. The Japanese file supplies the parcel count and standard shipping labels. The check detects missing translations for the shipping method heading and express delivery, then verifies fallback to the default language. Both generated and reflection-based schemas switch from Japanese to English and back.

See [formal analysis, coverage and mutation testing for order and display](quality.md) and [additional quality checks](assurance.md) for their scope and procedures.

## Standard verification

When changing a design decision, follow the examples and tests linked from the [design guide](design.md). Update the design and rationale in the same PR as the implementation and tests. Check that linked examples behave as described.

Use the .NET 11 SDK specified in [global.json](../global.json), a stable .NET 10 SDK and Python 3.9 or later. Run the commands from the repository root. On Windows, substitute `python` for `python3` if that is how you invoke Python.

```sh
python3 eng/verify.py
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --verify
```

The first command builds with warnings as errors and runs the console tests. It checks values, paths, comparisons and formatting across generated, reflection-based and handwritten schemas. It creates a package in a temporary directory, then runs the [order example](../examples/OrderReview/Program.cs) from a consumer with no reference to the source project. It compares the Markdown and HTML output file by file. It also runs the [reflection example](tree.md) from the package and checks the custom tree display against the generated version.

Open the HTML files in `artifacts/guides/` to see each verified program alongside its output. There is one file per runtime. On GitHub Actions, download the `usage` artifact from a successful [Verify run](https://github.com/Immutive/StructuralView/actions/workflows/verify.yml).

[Selection, comparison and display tests](combination-tests.md) enumerate small orders and check results against independently computed expectations.

The [tree reuse tests](../tests/ChangeReuse/ReuseBoundaries.cs) compare one order with two others concurrently. They check that reads and predicate failures are shared and that keys from a finished comparison can be released. The [order example](../examples/OrderReview/Program.cs) checks a price drop from 100 to 50. The [inventory example](../examples/OrderReview/Stock.cs) changes key casing in dictionaries and sets. The examples check lookups and subsequent comparisons.

The [package upgrade checks](compatibility.md) compare public declarations, generated results and diagnostics with the v0.2.0 baseline. Supplying the baseline nupkg also tests restore in both directions and the impact of replacing DLLs.

Both [the new app guide](package-usage.md) and [the separate model and app guide](../skills/structuralview/SKILL.md) run with SDKs 10 and 11, each time in a new directory with an empty cache. The [installation checks](../eng/verify_usage.py) inspect restored files, displayed results and the targets of the packaged README links.

A separate check uses the newest installed stable .NET 10 SDK to build the model and client as separate assemblies with the default language version. The client uses `Order.StructureSchema` and `Order.StructureFields` to retrieve the unit price of line 7. The check also verifies that the DLL file version follows the numeric package version and the assembly version follows its major version. The [dynamic fields and attribute-free examples](views.md) run on both .NET 10 and 11.

The second command checks [performance and memory](../benchmarks/README.md). Let concurrent builds finish before running timing measurements.

## Measure field extensions and evaluation

Run [measurements by extension scope](../tests/ExtensionScopes/Measurements.cs) separately. Omit `--measure` to run the standard tests for generated types and handwritten definitions.

```sh
dotnet run --project tests/ExtensionScopes -c Release -f net10.0 -- --measure
dotnet run --project tests/ExtensionScopes -c Release -f net11.0 -- --measure
```

The measurements distinguish extending every occurrence of an address, a shared definition and only the shipping address. They also compare reading one or all 256 grandchildren in a parts tree. `extend` measures adding a definition, `cold` includes selection and the first read, `read` reuses a schema with a selection, `changes` counts changes and `delta` sums the amount differences. Each operation checks the result and the number of value and key reads before warm-up, then reports the median of 13 samples. Compare time and allocations in the same environment.

## Compare other libraries

Use the [manual benchmarks](../benchmarks/Competitors/README.md) for matching by line ID and comparing calculated results. They run separately from standard CI. The [measurement records](../benchmarks/README.md#comparisons-with-other-implementations) link to both the measured code and results.

## Native AOT

On Linux x64, install a C/C++ linker and the zlib development package, then run the following command.

```sh
python3 eng/verify.py --aot
```

The checks compile and run native apps for .NET 10 and 11. They include an app with generated and explicitly defined schemas, an order example consuming the local package and a client with translations in a different DLL. The [inventory example](../examples/OrderReview/Stock.cs) saves and restores selections across generated and handwritten definitions and expects just two changes, in the selling price and the shipping code's spelling. Reflection-based paths require dynamic code generation and member metadata. The [OrderTree example](../examples/OrderTree/Program.cs) checks equivalent results under the regular .NET runtime.

### Include translations from another project

With .NET SDK 11.0.101, a Native AOT app fell back to the default language despite `ja/ShippingModels.resources.dll` being present in the published output. The Japanese resources in a `ProjectReference` dependency were missing from the native compiler's inputs.

The [consumer project](../eng/package-resources/ResourceClient/ResourceClient.csproj) uses the `IncludeShippingTranslations` target to set `AssetType` to `resources` for that DLL only when publishing .NET 11 Native AOT. If you encounter this symptom, adapt the target to the referenced assembly's name. The library leaves application build settings unchanged. The [client checks](../eng/package-resources/ResourceClient/Program.cs) cover missing Japanese keys, parent cultures, fallback to the default language and switching to and from English.

## Attach a package to a GitHub release

Follow the [package inspection procedure](distribution.md) for bundled files and debug data. Once distribution is approved, confirm that the push of the target commit to `main` passed verification. Prepare a tag for that commit and an empty draft release.

1. Manually run [Attach verified package to draft](https://github.com/Immutive/StructuralView/actions/workflows/release-package.yml) from `main`. Enter the tag in the form `v0.4.0`.
2. The workflow builds the package once from the tagged source. It verifies [Source Link](distribution.md#debug-the-version-you-installed) against GitHub and tests that file with the .NET 10 and 11 examples and Linux x64 Native AOT. After attaching it to the draft, the workflow downloads it again and compares the bytes with the original.
3. Copy the SHA-256 from the successful workflow summary into the release notes. Confirm the tag, target commit and attachment before publishing the approved version.

> The workflow leaves tag creation, asset replacement and release publication to the maintainer. If verification after upload fails, keep the release in draft and investigate the discrepancy.

For a downloaded package, [verify the digest or signature for its source](distribution.md#check-a-downloaded-file).

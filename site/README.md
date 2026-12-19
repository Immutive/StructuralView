# Build the documentation and Playground

[日本語](README.ja.md) · [Guides](../docs/README.md) · [Open Playground](https://immutive.github.io/StructuralView/playground/)

Read the [Pages editorial policy and site structure](EDITORIAL.md) before changing navigation or guides.

## Help a new reader decide

[Build](localized.py) the homepage code, typed fields, resource table, reports and `FirstView.zip` from the [quick start](../docs/quick-start.md). Compare the whole schema first. Keep field selection optional. Package checks compare both languages against the console transcript. Browser checks switch languages and reports with scripts enabled and disabled.

Reproduce the mismatch between the screen and report with [example 48](Scenarios/Case48.cs) at 50. In the diagram, switch the shared selection from unit price to subtotal to see the screen, report and audit log change together. Keep the C# comparison, alternatives and adoption criteria close to that example.

For customization, use the [three quote examples](../docs/first-schema.md). Show the model first and copy each complete program with its record at the end. Verify each output and the `--price-only` branch.

Start with the [multilingual quick start](../docs/quick-start.md) before the [matching tutorial](../docs/package-usage.md). The package checks [run the documented commands](../eng/verify_usage.py) on both SDKs using the actual release candidate. The [binary compatibility check](../eng/compat.py) runs consumers built against v0.3.0 and v0.4.0.

The Playground shows a labeled recording of example 48 on the default page, for matching inputs and when JavaScript is disabled. When a different example or input is requested, keep the links to both indexes and suppress the unrelated recording during startup and on failure. The browser checks cover startup delays, a failed script request, missing WebAssembly and retrying the same link. They also check both languages with JavaScript disabled. An actual startup error must only appear after the failure.

The [schema diagram](../docs/concepts.md) switches between outputs produced by [the compiled example](OrderSample/Tour.cs). Add line 8, add a subtotal and try all three shipping choices. Changing the input size must leave the selected line and its report unchanged. Check the tree, table and four source formats in both languages. [The fit guide](../docs/adoption.md) links to evidence for a team review.

## Reuse the first example and check the reading path

[Schema sources](../docs/schema-sources.md) adds three ways to build the schema to the [quick start](../docs/quick-start.md). [The assembler](../eng/schema_sample.py) checks the shared report loop. It supplies the same `Program.cs` to the copy button, `SchemaSources.zip` and the [.NET 10 and 11 verifier](../eng/verify_usage.py). The two ZIPs share the project, inputs and resources. [Independent checks](../eng/SchemaSampleChecks.cs) cover definitions, keys, paths, missing elements, values and transfer of selections. The diagram shows recorded results. Keep the Markdown table for readers on GitHub.

Run `python eng/dev.py check quick` to catch missing translations of sections, misplaced examples, missing guide registrations and circular setup links. When a page requires another page's setup, link directly to the section and update [PREPARATION](navigation.py). Keep the required introductions in [EXAMPLE_GUIDES](navigation.py). End each result cell in the [use case](../docs/use-cases.md) and [workflow](../docs/workflows.md) tables with ` · ` and the API name linked to its guide section. Link to the corresponding section in Japanese. The Playground takes its return link from that cell. The browser check follows the links in both directions and compares the copied program to the downloaded one.

For a first visit, give a reader one task without telling them which link or API to use. Ask them to reuse a report with an existing type, follow a reordered element or hide one change while keeping its history. Record the revision, language, starting URL, first choice, any point of confusion and their explanation of the result in [#168](https://github.com/Immutive/StructuralView/issues/168). Use the [prompts and recording sheet](READERS.md). To compare entry points, have different readers attempt the same task. Keep unobserved tasks pending.

## Try an order

Use the [OrderReview model](../tests/OrderExample/Order.cs) to compare two immutable orders. The editor replaces the selected snapshot when you leave a number field. All inputs stay in the browser.

1. Start with line 7. Its price falls from 100 to 50 and its quantity doubles. The subtotal stays at 100. Only the price and shipping change in the initial selection.
2. Edit the price to 75 and press Tab. The subtotal becomes 150. Include quantity to see a fourth change.
3. Choose **Save new** for line 7, switch to **All lines** and save again. Restore or delete either preset in the list. Your order edits stay in place.
4. Reset, then add one line under After and one under Before. Both get ID 9. Remove 9 and add another line on one side. Only that side advances to 10.
5. Switch Preview between tree, flat and grouped layouts, then hide shipping. Markdown, HTML, JSON and XML use the displayed fields. The comparison counter stays fixed. The total still includes the hidden change.
6. Try the separate [lazy price example](../examples/ViewComposition/PricedLine.cs). Quantity alone needs no price lookup. Unit price, total and tax share one lookup for the first line.

[Compare the two compiled C# examples](OrderSample/Program.cs) · [Selection code](Playground.Core/Picker.cs) · [Regression tests](Playground.Tests/Program.cs)

[Presets](Playground.Core/Editor.cs) store only the name and selection controls in this tab's `sessionStorage`. They survive reset and reload. When browser storage is unavailable, they last until you leave the page. By key and All lines also demonstrate the library's saved selections. Full order and Price filter are Playground settings. The JSON output tab contains a display report.

## Experiment by use case

Open a number in the [use case table](../docs/use-cases.md) or filter Examples in the Playground by number or API name. Vary the input, inspect the result and find the source and local command on the same screen. [Run a complete workflow](../docs/workflows.md) to combine operations.

A link such as [line matching at 50](https://immutive.github.io/StructuralView/playground/?case=48&value=50) opens the example with that input. Share the address after editing. Links use the example key and an integer from 1 to 99. They omit the default value of 7.

## Run locally

From the repository root, use the SDK in [global.json](../global.json), the .NET 10 SDK and Python 3.12 in a virtual environment. The first install and build need network access. Use Chromium with Japanese fonts to record both languages.

```sh
python -m pip install -r site/requirements.txt
python -m pip install -r site/browser-requirements.txt
python -m playwright install --with-deps chromium
python eng/dev.py check site --base origin/main
python -m http.server 8000 --bind 127.0.0.1 --directory artifacts/pages
```

Open [the local site](http://127.0.0.1:8000/). The static pages work under a subdirectory too. The browser test starts its own loopback server under `/StructuralView/`. It logs time to the first visible count and encoded framework bytes for this run. Network conditions, caching and hardware affect these numbers. Set `CHROMIUM_PATH` to use an installed Chromium instead of downloading one.

To refresh both README animations after building, install FFmpeg and run the optional recorder. Rebuild to include them in the generated site.

```sh
python site/record.py
```

## Keep every public API usable in the Playground

When you add or change an API, include its intended use in the same PR. Start with a user decision, give the model and input, call the exact overload and show an outcome you can check. Review the code as a caller. Could you select the wrong field, lose an error or need a string where a typed selector would work?

1. Prefer a [numbered example](Scenarios/Case22.cs). Register it in [Samples.cs](Scenarios/Samples.cs) and both [use case tables](../docs/use-cases.md). These examples run in WebAssembly. For tasks involving reflection, resources or file formats, you can also register a [workflow](../examples/Workflows/Program.cs), add both [guide rows](../docs/workflows.md) and provide both labels in [catalog.py](catalog.py). Use the same key in the guide and the registration. Link the guide row to the implementing C# file. The browser shows results recorded at build time for these tasks.
2. Add an independent check for what matters to the user. Prepare a candidate with the following commands. Compare the two files before copying anything.

```sh
python site/verify_examples.py --record
git diff --no-index site/expected.json artifacts/playground-api/expected.json
```

3. For each intentional difference, check the output against the example's purpose. [expected.json](expected.json) keeps the full text for 7 and 33 and a SHA-256 digest of the ordered UTF-8 JSON array of all 99 results per culture and example. A digest change alone also needs review. Inspect the raw arrays under `artifacts/playground-api/`, rerun the example with the affected inputs and compare with the base revision. Update the approved file only after review. CI never rewrites it.
4. Run [`python eng/dev.py check site`](../eng/README.md). Check the [public API index](../docs/public-types.md) for the source line and Playground link. When the generator adds a selection form, exercise it on a real model too.

### What the checks establish

- [The build](verify_examples.py) executes inputs 1–99 under `en-US` and `ja-JP` on .NET 10 and 11, checks repeatability, compares the runtimes and verifies the approved results. [Chromium](smoke.py) opens each example in both languages under the Pages subpath. It compares the input, output, source, command and URL at 7 and 33 and checks the order editor, saved settings and recovery from load errors.
- [Roslyn](../eng/PlaygroundApi/Inventory.cs) reads the public declarations of `Immutive.StructuralView.dll` and binds the published C# with the project's references and generator. The check distinguishes overloads, property reads and initialization, attributes, callbacks and individual enum values. Only sources registered in the Playground count. A test or an example mentioned solely in a guide cannot satisfy it.
- Coverlet checks .NET 10 execution at the call, constant or callback. It uses the enclosing expression or statement when there is no sequence point on that line. Type and attribute use is checked by the compiler. A line hit alone cannot distinguish two calls on the same line or establish the meaning of a result. Review the scenario and keep focused regression tests.
- The inventory counts authored APIs. Compiler-generated record helpers and members generated into each application model have separate [compatibility checks](../docs/compatibility.md). The [IL reference report](../eng/ApiUsage/README.md) also includes tests and generated code. Its totals use different rules.

## Update and publish

- Start a decision diagram with a comparison table that works on GitHub. The [diagram builder](decisions.py) checks both languages against C# results at input 50. [Browser checks](smoke.py) cover heading, API and example search, navigation, keyboard selection and replaying a shared result.
- Edit the [English guides](../docs/README.md) and their Japanese counterparts. Add both labels in [navigation.py](navigation.py). The site renders the checked-in Markdown, resolves local links and generates a separate search index per language. Ctrl/Cmd+K opens search. Only the Playground loads WebAssembly. The [public member index](../eng/ApiUsage/README.md) uses static references from the same build. When adding a use case, update both tables, [Samples.cs](Scenarios/Samples.cs) and the corresponding C# file. Include both languages in the first two comment lines.
- [Verify](../.github/workflows/verify.yml) tests the C# examples, builds a trimmed app with the real generator, checks translations and links, then drives Chromium. Pull requests have no deployment step. A push to `main` stores the tested site for 30 days.
- Set **Settings → Pages → Source** to **GitHub Actions**. [Publish Pages](../.github/workflows/pages.yml) deploys the matching artifact after the entire latest `main` push passes. It rechecks the commit and run before deployment. To retry, run Publish Pages on `main` while the artifact is available. After expiry, a new verified push is needed. Running Verify manually does not produce a deployment artifact.
- The site follows `main`. The previous site stays online until the quick start version is available on both GitHub Releases and NuGet.org. If a deployment was skipped, [verify the published package](../eng/README.md#publish-an-existing-release-to-nugetorg) and run Publish Pages on `main`. Building or publishing the site does not publish a NuGet package. [Inter](assets/inter-LICENSE.txt) is served locally under the SIL Open Font License.

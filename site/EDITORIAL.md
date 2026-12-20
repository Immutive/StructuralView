# Designing the StructuralView GitHub Pages site

[日本語](EDITORIAL.ja.md) · [Site checks](README.md) · [Library design](../docs/design.md)

## Help developers adopt StructuralView and keep using it

We want more .NET developers to use StructuralView where it helps. Give them a way to try it in one part of their own application, see which changes get easier and decide how far to adopt it. Say when a single lookup in ordinary C# is enough.

Two things support that decision.

- **Teach the design.** Separating immutable data from the ways an application reads and presents it lets developers add a view without adding another storage model. Show what changes and what stays in place.
- **Help people finish their work.** A developer landing halfway down a page from search should be able to try the next operation in their code and tell whether it worked.

When proposing a page, name the task that trips people up and the decision the page will help them make. Link straight to an existing section if it already answers the question.

## Follow the same field from the original to the next value

Route by what the reader has. Compare two existing values, [validate one](../docs/editing.md#validate-an-existing-model), or [edit a draft](../docs/editing.md) from one saved value. Identify release and development features at the point of choice.

Keep input, rule violation, correction, comparison and saving on one line in the introductory editing task. Show which value remains intact and when the reference changes. Readers who only need validation can go directly to the example for checking an existing model. Distinguish undoing an action, restoring a field and discarding a draft.

For each new feature, identify the decision it changes in an existing example. Link the observed result to the corresponding C# within that task. Introduce a screen or guide when the starting point or the decision changes.

## Start the release tutorial with diffs and multilingual reports from one definition

The library grew out of a practical need to share the same mechanism for detecting changes and producing reports, with translations declared in resources. Demonstrate three things in one runnable example on the homepage and in the quick start.

1. **Annotate a model.** Include a single value (`Scalar`), a nested object (`Group`) and a collection (`Repeated`). Show that generation covers the whole tree and that callers can reference the generated fields with type checking.
2. **Compare once and use the result twice.** Render the current state and the changes from the same `Compare` result. Start with the entire schema. Introduce `Select` when a task calls for a subset of fields or elements.
3. **Switch languages with the same comparison.** Connect the resource attribute to the .resx keys and their actual labels. The app provides field names. The library supplies translations for standard headings and change descriptions.

A one-field lookup is short but cannot demonstrate these benefits. Save space by moving setup and complete files into the runnable example. Keep the model, comparison, language choice and result visible on the homepage.

## Show what a change costs

The application keeps each input snapshot immutable and acyclic, including referenced objects. A schema is a tree of available fields and matching rules. An optional selection narrows the fields to read. Use `Read` for current values and `Compare` for changes between snapshots. Build display views from those results. Rows and columns belong to table output.

| Requirement | Where to make the change | What stays in place |
|---|---|---|
| Follow an element through a reorder | Define a stable key in the schema and select by key | An input type that already has the ID. Check compatibility with saved selections |
| Show a calculated value on one screen | Extend the schema and select the new field | Stored data and consumers of the original definition |
| Hide some recorded changes on screen | Adjust the display with `ForDisplay` after comparison | The comparison and logging code. Callers can still read the value, so enforce access separately |

In the [interactive diagram](../docs/concepts.md), vary the view while holding the inputs fixed. Hiding shipping leaves one visible change and two recorded changes. To avoid reading the field, leave it out of the selection before comparing. Readers should be able to explain the same choice for their own screen and change history.

## Give readers a way in

| Entry point | Reader's question | What to offer |
|---|---|---|
| Home | What is it for? | Follow **Define once. View anywhere.** with a model, a comparison and a language switch. Then investigate why a screen and a report disagree |
| [Guide index](../docs/README.md) and introduction | How much do I need to try? | Finish with [one app](../docs/quick-start.md) that demonstrates attributes, translations and output |
| Customization | Where do I adapt this to my requirements? | Choose a task such as [changing a view](../docs/concepts.md), [tracking elements by ID](../docs/package-usage.md) or [translating a display](../docs/display-defaults.md) |
| [Adoption](../docs/adoption.md) and concepts | Does this suit my application? | Give input constraints, where ordinary C# fits and conditions behind measurements so the reader can choose a small trial |
| Task guides and search | What do I change in my code? | Group work by definition, selection and comparison, display and export, persistence and upgrades. Explain essential terms locally. Link directly to any required setup |
| [API](../docs/public-types.md), Playground and verification | How does it behave and what can I rely on? | Connect the input, action, result and runnable source of the same example. Label recordings and distinguish released and development versions |

Give each guide one home in the [shared navigation](navigation.py). Keep the order of the menu independent of the steps of a task. Name follow-up links in other guides for the task they help with. Use the repository and NuGet READMEs as entry points. Maintain usage instructions in the sources that produce Pages.

## Give each decision one home

Split the material by what the reader wants to change. Each page owns one decision. Readers should be able to tell what will change and what they can keep, even when they arrive directly.

| Reader's question | Where the answer lives | How other pages use it |
|---|---|---|
| Can I get changes and localized reports together? | The [quick start](../docs/quick-start.md) owns the model, inputs, resources, comparison and output. | Generate the homepage example and the downloadable project from it. A reader can finish the quick start on its own. |
| Does using an existing type require rewriting the comparison? | [Schema sources](../docs/schema-sources.md) holds inputs and labels constant and varies only construction. | Link from the homepage and quick start as an option. Let readers change construction, selection and language independently in the three-stage diagram. |
| Do more fields require a new storage model? | [Add calculations](../docs/first-schema.md) extends an existing definition and reads it. | Treat `Extend` as a separate operation available on a schema from any source. |
| Can a screen and a history use the same input differently? | The [views diagram](../docs/concepts.md) holds the definition constant and varies selection and display. | Link the [display guide](../docs/display.md) and the [Playground](Playground/CaseBrowser.razor) in both directions. |

In a section reachable from search, explain the role of the example's types or variables in a sentence. Link to any required setup at the start, at the level of the specific section. Register cross-page setup in [PREPARATION](navigation.py). Keep those dependencies acyclic. Use ordinary task links for optional context and next steps.

Keep translated sections in corresponding order and put the same code in the same section. Checks compare heading levels and example placement. Review prose-only sections for the decisions they help readers make.

## Choose a task in the contents and try an example in the body

Name menus, guide listings, page titles, section headings and search results for an action, decision or concept. Someone unfamiliar with the example's industry should know why to open the link.

| Heading | Example immediately below |
|---|---|
| Follow the same element after reordering | Track line 7 by ID after it moves. A device ID plays the same role in a list of devices |
| Exclude a field from comparison or hide it on screen? | Compare change counts when skipping shipping and when hiding it |

Use concrete names and values in the body, diagrams, code, expected results and individual Playground controls. Point out what to substitute in the reader's own model. Avoid vague headings such as “Advanced” or “Usage” on their own.

## Help a reader who lands in the middle

For a task, start with the outcome and when it applies. Give the smallest working code or link to the exact setup and name the variables used here. Show the result before comparing API choices. Put detailed rules and limits next to the decisions they affect. Move a prerequisite ahead of the code when ignoring it could lose data, expose a hidden value or invalidate the comparison.

An index should help readers find a task. A reference should help them choose or check a rule. For a measurement, lead with the operation, input, version and limits of the evidence. Keep commands and detailed records available. Use the six questions as a review aid without repeating six headings on every page.

Read the last paragraph on its own. Does it say how to verify the result, handle a failure or continue the task? Link the relevant action. A page can end with a conclusive result. Use [the first-visit protocol](READERS.md) to check both findability and comprehension.

## Review the change

1. Read only the headings. Could someone working in a different domain find the right page and section? Ask first-time readers to substitute their own input and explain which parts of their code a display change would leave alone.
2. Follow a deep link. Check that the section gives enough context to prepare, act and verify without remembering variable names from another example. Check that both languages support the same decision.
3. Run the [site checks](README.md) for the learning path, known example terms, bookmarks, search and executable results. Record reader observations separately from automated checks.

When a PR changes the purpose or structure, update both editions of this document. Keep [writing research](https://github.com/Immutive/StructuralView/issues/167), [design history and open questions](https://github.com/Immutive/StructuralView/issues/168) in issues.

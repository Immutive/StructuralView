# How StructuralView models and compares data

[日本語](design.ja.md) · [All guides](README.md)

**The logical schema is a tree.** You choose rows, columns and tables when rendering tabular output. A hierarchical display and a line-item table for the same order use the same identities for the lines and report the same underlying changes.

**Each input is an immutable, acyclic snapshot.** To make a correction, create a new snapshot. You can share unchanged branches between snapshots.

This guide explains the design and the reasons for it. The [order example](../examples/OrderReview/Program.cs) uses the [order model and its two revisions](../tests/OrderExample/Order.cs). See the [verification guide](verification.md) for the checks to run after making changes.

| Lifetime | What to keep fixed | When to release it |
|---|---|---|
| Define → optionally select | Field IDs, rules and keys | Reuse this schema while the rules apply. |
| Capture → read or compare | Both snapshots, including collections and any price-list version | Keep them unchanged while any result is in use. A getter may run when details open. |
| Draft → validate and commit | Original snapshot, edits and rules | Keep until [editing](editing.md) is cancelled or a new value is accepted. |
| Result → screen or report | One result for the views you want to share | Release results when the screen closes. With `Where`, keeping one side can retain both inputs. |

For concurrent views, keep each caller's state independent. [Reusing a read result](#evaluation-and-reuse) can share values across comparisons. Your getters, predicates and comparers must also be safe to run concurrently. Comparing the same reference can skip reads entirely. To check editable inputs, [take independent snapshots](overview.md#take-snapshots-of-editable-data).

## Library value and concepts

Developers working with immutable business data can define a structure once for reading, transformation, comparison, editing and validation. Adding a screen should not require copying identity or decision rules. The last column refers to the goals below.

| Value | Concept | Constraint | Goal |
|---|---|---|---|
| V01 Share definitions | Schema and view | Add task-specific fields without tying the logical structure to screen columns. [Computed fields](../tests/StructuralView.ViewKeys/NamedPrices.cs) · [Schema accessors](../tests/ValidationContracts/SchemaIdentity.cs) | Reuse calculations and decisions |
| V02 Protect originals | Editing and validation | Validate the draft and preserve the original if commit fails. [Reject and retry](../tests/EditingContracts/DeclaredValidation.cs) | Validate input before saving |
| V03 Navigate safely with types | Identity and selection | Distinguish keys from positions and never restore selections by translated labels. [Restore columns](../tests/SelectionContracts/StoredColumns.cs) · [Timestamp keys](../tests/EditingContracts/KeyIdentity.cs) | Track the same item, Carry settings forward |
| V04 Explain changes | Comparison | Distinguish selection before comparison from hiding results. [Hidden changes](../tests/DisplayContracts/DisplayChanges.cs) | Account for changes |
| V05 Switch languages | Presentation | Share StructureDisplayResource for labels and validation messages. Preserve identity and decisions across translations. [Validation text](../tests/ValidationContracts/Program.cs) · [Missing translations](../tests/ValidationContracts/TranslationAudit.cs) | Present one result to different audiences, Validate input before saving |
| V06 Choose output | Projection | Preserve value state and origin in tables and trees. [Report checks](../tests/RenderContracts/StructuredReports.cs) | Present one result to different audiences, Find records to review |
| V07 Start with little code | Source generation | Keep internal generated names out of routine operations. [Generated code](../tests/StructuralView.GeneratorTests/Program.cs) | Reuse calculations and decisions, Validate input before saving |
| V08 Handle large inputs | Evaluation and reuse | Avoid unnecessary reads. Measure time and allocations under matching conditions. [Table validation cost](../tests/EditingContracts/DeclaredValidation.cs) | Reuse calculations and decisions |

## Business problems and adoption goals

A reviewer sees only a price change, but the audit report lists two changes for the same order. What was the other change? Suppose both the price and shipping changed, but the reviewer approves discounts only. Compare both fields and hide shipping in the review view. The total is two, including one hidden change. Comparing only the price cannot tell the auditor whether shipping changed (example 49).

**Adopt StructuralView to explain consistently which fields you read, which items correspond and what changed as you add screens and reports.** Share definitions and results for the same decision and vary the presentation by role. If decisions need different comparison scopes, select the fields before comparing.

Numbers refer to [use cases and regression tests](use-cases.md). An example can support several goals. Use the [workflows](workflows.md) to see how the operations fit together.

| Goal | Problem | What to verify | Examples |
|---|---|---|---|
| **Account for changes** | A history built from the review screen misses changes handled by other teams. | Trace [counts and counterparts](#display-and-output) back to one comparison. Expanding a new line still leaves one addition. | 03, 05, 06, 29, 30, 31, 36, 40, 49 |
| **Track the same item** | Sorting or translation can lead a reviewer to compare different lines. | Choose [keys or positions](#match-elements-and-compare-values) for the task. Distinguish line 7 from the new first line, 8, even when prices match. | 02, 08, 09, 10, 11, 14, 17, 19, 39, 41, 42, 43, 47, 48 |
| **Find records to review** | A blank or a placeholder can mask the difference between an unset value and a failed import. | Use [lookup status and value state](#value-state-and-lookup-status) to select only products that recovered from import errors. | 17, 18, 20, 21, 22, 37, 45 |
| **Reuse calculations and decisions** | Implementing pricing per screen leads to conflicting charges and repeated price lookups. | Choose [where rules apply](#additions-and-their-scope) and [reuse results](#evaluation-and-reuse). Charge different rates for parts and labor with the same ID. | 01, 02, 03, 04, 05, 06, 07, 13, 14, 15, 16, 34, 38, 39, 40, 41 |
| **Carry settings forward** | Moving columns or changing keys can silently redirect saved selections. | [Check selections on restore](#application-responsibilities-for-calculations-and-persistence) to distinguish fields you can reopen from those the user must repair. | 12, 19, 23, 24, 25, 26, 27, 46, 47 |
| **Present one result to different audiences** | Rounding and layout can obscure why a Japanese operations screen and an English audit report differ. | Trace changes through different [displays and outputs](#display-and-output). Explain a difference even when the rounded prices look identical. | 11, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 43, 44, 45, 49 |
| **Validate input before saving** | Start and end can each be within bounds but in the wrong order. | [Validate a time window](#validate-a-time-window) and flag both fields when the start exceeds the end. | 50 |

## Library and application responsibilities

| Area | StructuralView provides | The application handles |
|---|---|---|
| Input and editing | Read on demand, manage drafts, check declared rules, provide editors and build new values. | Supply immutable, acyclic inputs and decide business rules, permissions, commit and cancellation timing, and persistence. |
| Matching and calculation | Apply configured keys, positions, comparers and calculations to produce values and changes. | Decide product identity, pricing, tax and approval rules. Adapt different models to a common definition for comparison. |
| Display and audit | Preserve the connection to each change while formatting and arranging output. | Enforce permissions and restrict the data sent. Record who approved what and when, and retain audit evidence. Hidden values can remain accessible. |
| Persistence and migration | Save and restore selections, compare definitions and report mismatches. | Manage storage and register rules again. Verify successor products and unit changes before deciding whether to migrate. |

If a reviewer must never receive shipping data, compare the order for audit in an authorized context and send only permitted information to the reviewer. Hiding a field alone cannot enforce this restriction. For one-off lookups or mapping between types, see the [adoption guide](adoption.md).

## Design public APIs through examples

Every public API needs a task you can try in the Playground. Include the example, both language guides and observable results in the same change. Start with a decision the user needs to make. For instance, [case 22](../site/Scenarios/Case22.cs) distinguishes a recovered error from matching text and an unavailable price. The [bin migration](../examples/Workflows/Audit.cs) checks whether two paths can identify the same shelf after a change in representation.

**Check the contract from the consuming project.** A generated type can work in its own assembly yet be inaccessible to a client after packaging. Use the real model and generator when changing generated selections. Check overloads and error cases individually. [CI connects public declarations to published examples](../site/README.md). Review the flow from input to result as a user would. If the task requires an awkward conversion or an unsafe string, record that finding and reconsider the API. [Example 39](../site/Scenarios/Case39.cs)

## Immutable inputs

The [example that changes a shipping address and the price on line 7](../tests/ChangeReuse/ImmutableInputs.cs) uses a `record` for the order and an `ImmutableArray<Line>` for its lines. It creates a revision with `with` and `SetItem`, sharing the billing address and line 8 with the original. Initially the shipping and billing addresses refer to the same object. They have distinct logical positions. The comparison reports two changes, to the shipping address and the unit price. [Example 40](../site/Scenarios/Case40.cs)

- Keep everything reachable from the root immutable, including child objects, collection contents and order, keys and objects used as scalar values. Do not mutate the input through a raw value you read. Arrays and lists are fine if everyone who holds a reference leaves them unchanged. Copying a `record` or exposing a read-only interface gives no guarantee about nested objects.
- Getters, conversions, predicates and comparisons must be free of side effects and produce stable results for the same inputs and rules. Keep external values used by those rules fixed too. Equal keys must have equal hash codes. If you use the schema concurrently, make those operations safe to call concurrently.
- The library reads values on demand and can skip comparing identical references. It neither copies the entire input nor watches for changes. If an editor uses a mutable model, capture a separate snapshot at each point in time. Supplying the same edited instance twice cannot recover its previous state.
- Definitions may be self-referential or mutually recursive. In the input, separate branches may share a subtree, but a path must never return to an ancestor. Reading and comparing only visit what they need. A selection or an early stop can leave parts of the input unchecked.

## From a definition to a result

```text
StructureSchema<T>                         Definition independent of the input
├─ Read(input) → StructureTree             Values from one input
│  └─ ForDisplay(style) → StructureDisplayTree
├─ Compare(before, after) ───────────────┐ Two inputs
└─ CompareTrees(left, right) ───────────┴→ StructureComparison
   ├─ Before / After → StructureTree       Values on each side
   ├─ Changes → IEnumerable<StructureChange>  Changes by logical position
   └─ ForDisplay(style) → StructureDisplayComparison
```

### What you know before reading an input

`StructureSchema<T>` is an immutable definition of the field structure, how to read values, how to match elements and how to compare values for equality. Source generation from a model, manual definitions with `StructureSchema.Define<T>` and explicit reflection with `StructureSchema.From<T>` should produce the same results for equivalent definitions and the same inputs.

| Field kind (`StructureFieldKind`) | Children | Order example |
|---|---|---|
| `Scalar` | A single value with no children | Unit price or calculated subtotal |
| `Group` | Named children | Shipping options contain a shipping fee |
| `Repeated` | One element definition | Every order line uses the same definition |

An element can be a scalar or a subtree with groups and further repeated fields. For a dictionary, `GetFields(parent)` returns a [key definition](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs) with `IsMapKey` set to `true` alongside the value definition.

In the [shipment example](views.md#navigate-nested-collections), the outer collection matches shipments by ID and the inner collection matches quantities by position. Even with no shipments, `GetFields(parent)` lets you explore the element definition. For a recursive branch, supply a depth limit such as `schema.GetDescendants(parent, maxDepth: 2)`. Depth 1 includes immediate children, depth 2 also includes grandchildren. An unbounded traversal of a recursive branch throws `InvalidOperationException`. [Example 41](../site/Scenarios/Case41.cs)

In the [order example](selection.md#select-fields-from-the-order-tree), `Order.StructureFields.Lines.UnitPrice` refers to the unit price definition shared by all lines. `Order.StructureFields.Lines.ByKey(7).UnitPrice` selects the unit price of line 7. Neither expression reads an amount yet.

The same principle applies to [nested lists](generated-shapes.md#nested-lists). For quantities `[[1]]` and `[[2]]`, the comparison matches the outer and inner positions and then compares the quantities. It finds one change even though the lengths match at each level. The generator reports unsupported shapes and declared types with no readable public fields or properties at the original declaration.

A manually defined `Sequence` also has one element definition at each level. A field's comparison and display rules, contract and stable ID survive [placement in a list](../tests/SelectionContracts/StableIds.cs). A duplicate field ID at the destination is rejected when building the definition.

### Decide how to handle a type

**Choose the unit of change in the definition.** If each screen or schema provider decomposes a price differently, audits of the same revision can disagree on what changed. The declaration determines whether to compare a value as a scalar or explore its structure. [Source generation and reflection](generated-shapes.md) read the model's attributes. You can also supply [typed rules](type-rules.md) for existing models. Member and element settings take precedence over type defaults, leaving defaults in effect elsewhere. A type that the generator cannot handle never switches to reflection automatically. [Example 01](../site/Scenarios/Case01.cs) · [Example 02](../site/Scenarios/Case02.cs) · [Example 06](../site/Scenarios/Case06.cs) · [Example 07](../site/Scenarios/Case07.cs)

Changing a group into a scalar removes the paths used by saved selections of its children. The generator and reflection share [`KnownScalarTypes`](../src/StructuralView/Engine/KnownScalarTypes.cs) for built-in scalars. When adding a type, check for unrelated types with the same name and [restore the same selection across both implementations](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs). In [example 01](../site/Scenarios/Case01.cs), the stock count is a scalar. [Example 06](../site/Scenarios/Case06.cs) uses type and member declarations to report a change to a whole price or to its amount. [Generator tests](../tests/StructuralView.GeneratorTests/Program.cs) compare both shapes with reflection.

### What you learn when reading an input

Follow `StructureNode.Children` from the root of a `StructureTree` to reach actual elements. The resulting nodes have one of two kinds (`StructureNodeKind`), `Group` or `Scalar`. [Example 08](../site/Scenarios/Case08.cs)

An order's list of lines becomes a `Group` with one child per line. An empty list is a `Group` with zero children. A null list becomes a `Scalar` with a null value at that position. Compare a scalar element directly or descend into the children of a group.

| What you want to identify | What to use | Example |
|---|---|---|
| A field in the definition | `MemberId` within its parent, or the pair `SchemaId` and `Id` to identify its place in the schema | The unit price definition for every line |
| A position in the input | Member IDs, keys and indices in a `StructurePath` | The price of line 7 |
| The selection that requested a value | `StructureValue.SelectionIndex` | Zero-based position of the argument to `Select`. Null when reading the full schema. |
| A label on screen | `StructureDisplayNode.DisplayPath` | `明細・7・単価` in Japanese. Use `GetSourcePath()` for the original position. |

One selection can return many values or none. If you request lines 7 and 8 separately and both are missing, the paths of the two results stop at the same parent list. [`SelectionIndex`](../src/StructuralView/StructureTree.cs) tells you which request each result belongs to. Avoid using display labels or path strings as persistent field identifiers. See the [tests for missing and multiple results](../tests/SelectionContracts/Program.cs). [Example 17](../site/Scenarios/Case17.cs)

**Use the same matching rules for lookup and comparison.** A case-sensitive lookup could lose a shelf that a case-insensitive comparison paired. `tree.TryGetNode(path, out node)` searches this tree from the root. Positional lookup uses indices from before selection. Keyed lookup uses the same matching rules as comparison. With case-insensitive keys, the original key `"a"` can find `"A"` in the revised tree. The node's path retains the actual spelling `"A"`. Looking up the path of a missing value can return the last parent reached. See the [path and key tests](../tests/ChangeReuse/Program.cs). [Example 10](../site/Scenarios/Case10.cs) · [Example 42](../site/Scenarios/Case42.cs)

## Define fields, select a scope and choose a display

| Goal | Operation | What changes |
|---|---|---|
| Omit the subtotal and add tax in a quote | `Without`, `Extend`, `Transform` | The derived definition changes. The original schema stays available. |
| Match a top-level list by ID instead of position | `WithKey` | Matching for this repeated field. Use `WithComparer` for equality of individual values. |
| Compare just the unit price of line 7 | `Select` | Limits reading and comparison. The original definitions remain available for inspection. |
| Omit shipping from discount review | `StructureItemStyle.Hidden` or `StructureStyle.HiddenPaths` | Limits the display. The underlying values and changes remain available. |

**Finish composing the definition before calling `Select`.** If you select the price of line 7 and the subtotal of line 8 and then add tax, it is unclear which lines should supply tax. Defining tax first lets you choose its scope like any other field. The [quote test](../tests/DisplayContracts/Quote.cs) restores the same selection and checks the same changes for three ways of defining a schema.

### Additions and their scope

Adding a calculation model introduces scalars or groups in the logical tree. When you call `Extend` on the root or a repeated field, you can supply the extra definition together with an input conversion. Two different conversions of the same model count as separate additions. The conversion runs on demand when a selected field needs it. Within one evaluation, fields on the same target share the conversion. See [adding calculations to lines and restoring a selection](extensions.md).

**Scope computation reuse to a placement.** Sharing a result between part 7 and labor item 7 could charge both at the same rate. When you [add calculation fields in bulk](bulk-pricing.md), each destination gets the scalars as immediate children. A conversion result is specific to its destination, even if two destinations have identical keys or inputs. A stable ID on the calculation model would fail to distinguish multiple placements, so bulk registration rejects it. If the model contains groups or repeated fields, apply `Extend` at each destination individually. [Example 14](../site/Scenarios/Case14.cs)

For bulk additions of scalars, `ExtendAll` targets the original declared type. `ExtendShared` targets the specific shared definition instance. One contract for an addition can apply to multiple placements that you select separately. To derive just the parent without propagating the change to a self-reference, use `ExtendRoot`. You cannot reuse an excluded ID in the same declaration. See [sharing and recursion](../tests/ExtensionScopes/Program.cs) and [contracts at each placement](../tests/ExtensionScopes/Metadata.cs). [Example 13](../site/Scenarios/Case13.cs)

### Selection and reverse lookup

[Generated predicates for a list](selection.md#filter-by-product-code) encode both the declared type and the path to that list in the type system. Even when two lists use the same line type, a predicate field from one list causes a compile error on the other. This distinguishes a shared field definition from a predicate tied to a specific list. The number of generated types is independent of recursion depth.

**Keep the origin of each selection so a view can lead back to its definition.** You can mix static selection expressions and choices built with `GetSelection` in one `Select` call. Labels can be translated or duplicated, so `TryGetField` checks the origin of a selected change or display node before resolving it to a definition. An identical path in another definition is insufficient. See [reverse lookup from a change or display node](selection.md#trace-a-change-or-display-node-back-to-a-field). [Example 16](../site/Scenarios/Case16.cs) · [Example 30](../site/Scenarios/Case30.cs)

A dictionary key and its value share a logical position. Select only keys with `AllKeys()` to avoid reading the product values. When requesting both, use `IsMapKey` and `SelectionIndex` on items in `Values` to tell them apart. For rectangular arrays use the actual index in each dimension. See the [dictionary and array tests](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs). [Example 19](../site/Scenarios/Case19.cs)

## Match elements and compare values

Match corresponding elements first, then compare values at matching positions. An element present on one side only yields `Added` or `Removed`. Different values at corresponding positions yield `Modified`. Changing the equality rule for unit prices leaves line matching by key unchanged.

- **Decide whether to follow a line or a position.** Equal prices cannot tell you which of two lines moved. In a positional list, `ByIndex(0)` refers to the original first element. In a keyed list, `ByKey(7)` follows the same line through a reorder. A change in relative order among the keys included in the comparison and present on both sides yields `Reordered` on the list. [Example 09](../site/Scenarios/Case09.cs) · [Example 48](../site/Scenarios/Case48.cs)
- Dictionaries match by key and sets by element equality. A change in enumeration order alone produces no difference for ordinary dictionaries and sets. When the actual input is an `OrderedDictionary<TKey, TValue>`, the comparison also checks the relative order of surviving keys, as for a keyed list. See [matching rules and scope](keys.md#check-key-presence-and-matching-rules) and the [dictionary and set tests](../tests/ChangeReuse/CollectionSemantics.cs).
- Suppose `Where` selects prices of at least 100 and a price drops from 100 to 50. Reading the revised order alone excludes the line. During comparison, one side qualifies, so both sides participate and the result is `Modified`. You can tell a price falling below the threshold from an actual deletion.
- An absent element yields `Missing`, a null intermediate parent yields `NullAncestor` and a field reached with a null value yields `Present`. `All()` on an empty collection returns zero results. [Example 20](../site/Scenarios/Case20.cs)

### Value state and lookup status

**Separate lookup status, domain value and presentation.** Retrying by displayed text could include valid products whose placeholder matches an error message. The [price recovery example](price-recovery.md) uses `StructureReportValue<T>` for one scalar. An ordinary value, a placeholder, an unavailable value and an error reported by the input are distinct values. Each has `StructureValueStatus.Present` if the field was reached. A getter exception propagates as an exception. See [comparing and displaying states](../tests/StructuralView.MetadataAcceptance/Program.cs) and [detecting price recovery](../tests/TypedPricing/PriceRecovery.cs). [Example 22](../site/Scenarios/Case22.cs)

A [custom state type](type-rules.md#preserve-a-custom-state-type-through-comparison-and-display) retains its original type when read. `WithVariant` declares the underlying type and how to extract an ordinary value. Specify comparison and formatting rules separately when you need to override them. [Example 21](../site/Scenarios/Case21.cs)

## Evaluation and reuse

Building and exploring a schema reads no input data. Evaluation reads the selected values as well as keys for matching and values needed for predicates. Keep [inputs immutable](#immutable-inputs) while reusing any result. [Example 15](../site/Scenarios/Case15.cs)

**Reuse a result for the same snapshot.** Starting over for an audit or a second view after checking whether to save repeats work and can repeat failures. One `Read` or `Compare` result shares values and failures already encountered. For changes and details on both sides, use `Changes`, `Before` and `After` from the same comparison. Calling `Read` again starts a new evaluation. See [getter counts and failure reuse](../tests/ChangeReuse/TreeReuse.cs). [Example 03](../site/Scenarios/Case03.cs) · [Example 34](../site/Scenarios/Case34.cs)

A screen that needs only the first change should not trigger later getters or their exceptions. [`ChangeCache`](../src/StructuralView/StructureTree.cs) shares the changes already read and marks the list complete only after successful enumeration. [Stopping early or encountering a later exception](../tests/ChangeReuse/Program.cs) still allows the next enumeration to reuse the first change. [Example 03](../site/Scenarios/Case03.cs) uses `HasChanges` to decide whether to save a quantity and checks it against the change stream. [CheckCaching](../tests/SelectionContracts/Program.cs) verifies that opening the details reuses the reads and comparison.

When you [pass the same order instance twice](../tests/ChangeReuse/SnapshotSharing.cs), `HasChanges` and `Changes` on `Compare(order, order)` and a call to `VisitChanges` can detect that nothing changed without reading the input, even after a selection. The root reference is identical and the input is immutable. Getter exceptions are deferred until you request details that require the value. The two sides share that evaluation. Distinct instances are compared normally even when equal.

To compare a previously read order with a later revision, [pass two trees read by the same schema instance to `CompareTrees`](selection.md#compare-an-order-you-already-read). Identical schema IDs and paths cannot establish that getters and matchers are equivalent. Selecting the same fields again creates a separate source of results. [Example 05](../site/Scenarios/Case05.cs)

In the [external order and internal quote example](../tests/ChangeReuse/CommonOrder.cs), the application first converts currency units and line keys to a common model. It reads both sides through one definition. The library cannot infer equivalent meanings from names or IDs across definitions.

A comparison reuses values and predicate results for each input. Which elements qualify depends on the opposite input. A tree read independently remains unchanged. A comparison's `Before` and `After` already account for predicates on the other side, so keep the original `Read` results for later comparisons. See [concurrent comparisons against different revisions](../tests/ChangeReuse/ReuseBoundaries.cs).

For selections without predicates, you can use one side's tree and its `Values` independently of the opposite input. With `Where` or `WhereDisplayValue`, advancing one side can require the other side's predicate result. Both inputs may remain in memory. See [retaining a single side](../tests/ChangeReuse/SnapshotSharing.cs).

When you compare only the immediate scalars of a calculation model added to every element of a repeated field, the results can be shared per element. This avoids building every intermediate node up front. Opening details reuses those calculations to trace the original logical positions. The actual positions on both sides survive different key spellings and element orders. See [comparing and reusing added calculations](../tests/TypedPricing/ViewComparisons.cs) and the [cost of sharing unit prices](../benchmarks/price-sharing.md).

**Let the caller stop aggregation.** A decision based on the first change needs no notifications for the rest. For a one-time aggregation, use `VisitValues` and `VisitChanges`. Returning `false` from a visitor stops notifications and traversal at that point. Matching keys and predicate inputs may have been read already. Optimized array traversal preserves element definitions, logical positions, notification order and early stopping. See the [traversal tests](../tests/SelectionContracts/ArrayVisits.cs). [Example 04](../site/Scenarios/Case04.cs) · [Example 38](../site/Scenarios/Case38.cs)

## Display and output

**Separate defaults from view overrides.** Changing a shared definition to show shipping internally would also alter the quote. You can validate the model's [display defaults and translation keys](display-defaults.md) before reading any input. Per-screen overrides leave the parent definitions and matching keys unchanged. [Example 28](../site/Scenarios/Case28.cs) · [Example 33](../site/Scenarios/Case33.cs)

`ForDisplay(style)` applies labels, formats, display order and visibility from `StructureStyle`. Use [`WithElement`](collection-display.md#format-dictionary-values-and-array-elements) for the immediate elements of a repeated field. It leaves descendants and other occurrences of the same type alone. Use `GetCounterpart` to follow a match across sides. Changing the [language or number format](display.md#language-and-number-formats) leaves the original `Changes` intact. The [quote example](display-defaults.md) checks for missing translations before reading data. An explicit `WhereDisplayValue` predicate, however, uses formatted text to decide what to read and compare. [Example 18](../site/Scenarios/Case18.cs) · [Example 32](../site/Scenarios/Case32.cs)

Suppose a reviewer approves unit price discounts while another team sets shipping. The reviewer needs only the price, but an auditor needs both changes from the same order revision. Counting visible rows would omit a shipping change from an audit when the screen hides the fee. Build the display after comparing and keep hidden changes in the total. [`HiddenChangeCount`](../src/StructuralView/StructureDisplayComparison.cs) gives the hidden portion. [Example 49](../site/Scenarios/Case49.cs) shows [how this differs from restricting the comparison](../tests/DisplayContracts/GuideChoices.cs).

**Choose rows and columns at output time.** A blank cell alone cannot distinguish an absent value from a field omitted from the layout. One comparison supports [hierarchical displays and long or wide tables](../examples/OrderReview/tables.md). `StructureLayout` controls the output layout. Hidden values and identifying keys can remain in the underlying results. The application must enforce access control. [Example 37](../site/Scenarios/Case37.cs) · [Example 44](../site/Scenarios/Case44.cs) · [Example 45](../site/Scenarios/Case45.cs)

**Count changes at comparison time.** Counting each child of an expanded new line would inflate the audit total just by expanding the view. Each side can have its own display rules. Each change has a single visibility classification. Adding a branch still counts as one change when the display expands it into multiple children. See [tracing changes](display.md#inspect-individual-changes) for matching nodes across sides and accounting for hidden items, and [comparison table layout](rendering.md) for expansion depth. [Display keys](collection-display.md) and the visible depth never change the logical position used in a comparison. [Example 11](../site/Scenarios/Case11.cs) · [Example 29](../site/Scenarios/Case29.cs) · [Example 31](../site/Scenarios/Case31.cs) · [Example 43](../site/Scenarios/Case43.cs)

When [rendering an existing display](rendering.md#reuse-a-display), you keep the labels, display keys, formatted values and translations determined by `ForDisplay`. You can change the layout. Rendering the same display to multiple media does not call the translation or formatting functions again. Apply another style to the original tree or comparison to choose different fields or formatting. See [rendering again and concurrent use](../tests/RenderContracts/ComparisonLayout.cs) and [expanding a dictionary on one side only](../tests/RenderContracts/DictionaryTables.cs). [Example 36](../site/Scenarios/Case36.cs)

[JSON and XML reports](rendering.md#export-the-displayed-report-as-json-or-xml) use the same display and layout as Markdown and HTML. Table cells are strings and their positions carry meaning. This preserves localized formatting and duplicate headings. Only the layout introduces rows and columns. For persistence use the selection and definition APIs. [Output checks](../tests/RenderContracts/StructuredReports.cs) [Example 35](../site/Scenarios/Case35.cs)

## Application responsibilities for calculations and persistence

Define calculated results as `Scalar` fields. The application owns calculations and rounding rules, including interpreting, storing and executing user formulas or scripts. If several calculations use the same price list, make the shared lookup explicit as in the [input conversion and lazy evaluation example](views.md#share-a-price-lookup). The library cannot infer shared work inside independent getters.

| Question | Operation | What it checks |
|---|---|---|
| What changed since the previous definition? | `ExportStructure` and `StructureDefinitionSnapshot.Compare` | Differences in field placement, declared types and policy IDs |
| Can the user select the same fields again? | `SaveSelection` and `RestoreSelection` | Whether saved selections resolve under the current definition and matching rules |

**Check saved selections and business compatibility separately.** Report removed columns in request order. Check for changed calculations even when every column resolves. A selection can still resolve after a type or calculation has changed meaning. Rebuild the executable definition in the application, check the compatibility you need, then restore the selection. Update the policy ID when you change what a function does. A tax rate change under the same ID is invisible to a definition comparison. See [restart and migration](restart.md) and [registering calculations again for recursive parts](../tests/ExtensionScopes/Reopen.cs). [Example 23](../site/Scenarios/Case23.cs) · [Example 25](../site/Scenarios/Case25.cs) · [Example 27](../site/Scenarios/Case27.cs) · [Example 47](../site/Scenarios/Case47.cs)

To keep saved columns aligned with the screen, [`RestoreSelection`](../src/StructuralView/Definitions.cs) rejects a selection if any request fails. Version 1 cannot distinguish positional and keyed matching for `All` or establish the original rule for `ByKey`. [`PreparedFieldSelection`](../src/StructuralView/Engine/PreparedFieldSelection.cs) rejects [requests that require reselection](../tests/StructuralView.ViewKeys/Program.cs) because current rules cannot establish past intent. [Duplicate JSON properties in the same object](../tests/SelectionContracts/StoredDocuments.cs) also invalidate the whole document. Removing shipping in [example 23](../site/Scenarios/Case23.cs) makes [restoring the entire selection](../tests/SelectionContracts/Program.cs) fail even though the price is valid. [Example 25](../site/Scenarios/Case25.cs) shows [all repairs by original column number](../tests/SelectionContracts/SelectionScreen.cs).

Keep the rule that matches elements by key separate from the rule that compares their values. A scalar's effective `Equality` policy ID follows its comparer through type, member and element declarations. Adding meaning or units with `WithContract` preserves this ID unless explicitly replaced. Registering a comparer without an ID removes the previous ID to avoid attributing new behavior to an old rule. [Comparison checks](../tests/SelectionContracts/UpdateAudit.cs)

When opening a [reflected child definition](../tests/TypedPricing/TypeRules.cs), resolve the rules relative to the declaring type. A containing group or a view may have a different input type. Reusing the host's rules could change the comparison when the app reads the same element separately.

A [scalar declaration used recursively](../tests/ExtensionScopes/RecursiveContracts.cs) carries its contract alongside its getter and comparer. Overriding just the parent's `Name` with `WithComparer` leaves children and grandchildren with the originally declared comparer and comparison ID.

When saving a definition, the library records distinct nodes along the paths to overridden placements. Other paths share the declaration. Two paths with the same sequence of IDs can still return to different rules at the next recursion. A definition comparison follows matching paths through both versions and compares the effective contracts for each pair of nodes reached. Descendants of the same pair only need to be checked once, so no recursion depth limit is needed here. See [checking rules in recursive definitions](restart.md#check-comparison-rules-in-recursive-definitions).

**Separate field identity from placement.** Moving shipping from a quote to an invoice should not by itself force users to select the field again. Use [stable IDs](stable-ids.md) to track a field across a change of parent. Automatic IDs depend on placement. Even with stable IDs, restoration checks the surrounding repeated fields and their matching rules. An ID alone cannot determine which element a field moved to. [Example 12](../site/Scenarios/Case12.cs) · [Example 26](../site/Scenarios/Case26.cs)

[Storing selections in separate columns](selection-parts.md) uses the same format 2 information as JSON. Preserve selection order, the order of repeated levels, matching rules, key encoding and its version. The application owns the database schema and registration of functions at startup. See the [compatibility policy](compatibility.md). [Example 24](../site/Scenarios/Case24.cs)

[Enum keys](../tests/StructuralView.ViewKeys/FlagSelections.cs) use the declared key type and its underlying integer. The codec ID includes signedness, width and a SHA-256 digest of the assembly name and qualified type name, including generic arguments and excluding assembly versions. The schema supplies the type. Restoration never loads a type named in the input. The numeric payload keeps aliases equivalent and preserves unnamed bits independently of display labels and culture. Reassigning a number to a new meaning requires an application migration. [Example 46](../site/Scenarios/Case46.cs)

## Verify the design

The [use cases and regression tests](use-cases.md) connect each principle to executable code.

| Behavior to check | Runnable example or test |
|---|---|
| Match a shipment by key and a quantity by position. Reordering and table layout preserve the changed location. | [CheckLogicalTree](../tests/SelectionContracts/Program.cs) |
| Distinguish a missing element, a value outside the predicate and a changed rule. | [CheckStates, CheckPredicate, CheckRuleMigration](../tests/SelectionContracts/Program.cs) |
| Associate multiple missing values that stop at the same parent with their requests. | [CheckOrigins](../tests/SelectionContracts/SelectionScreen.cs) |
| Hiding shipping still leaves two underlying changes, unit price and shipping. | [Order display example](../examples/OrderReview/Program.cs) |
| Trace corresponding nodes on both sides after sorting or hiding items. | [Display tests](../tests/DisplayContracts/DisplayTree.cs) |

Run the nested selection and quote comparisons from the repository root.

```sh
dotnet run --project tests/SelectionContracts -c Release -f net10.0
dotnet run --project tests/DisplayContracts -c Release -f net10.0
```

Both programs also run [exhaustive checks on small inputs](combination-tests.md). The two commands above end with these messages when the selection and display checks succeed, respectively.

```text
項目の選択・取得・比較を確認しました。
表示属性の照合に成功しました。生成・Reflection・実行時定義、3 通りの言語と書式
```

Use [the adoption checklist](adoption.md) to decide whether this lifetime fits your application.

**Development preview below.** [Try the draft workflow](editing.md) to see how input errors differ from model constraints.

## Validate a time window

In [example 50](../site/Scenarios/Case50.cs), set the start to 7, then 33. The end stays at 20. Both starts pass the individual range check. The second window violates the ordering rule, so one issue identifies both endpoints.

Reference `Immutive.StructuralView.Validation` and call `schema.Validate(model)` on a complete snapshot. Use DataAnnotations on properties and `StructureRule` on a static Boolean method for related values. Its arguments follow the declared member order. The generator detects `StructureRule` on reachable top-level, non-generic partial classes and records in the same project. It checks signatures and generates calls. Metadata lookup still requires reflection. Keep model metadata when trimming. The constructor rejects invalid intervals. The editor calls the same rule on the proposed values before construction. With a start of 33, inspect `edit.Validation` for a single violation and `edit.Problems` for its two field addresses.

Use the complete schema for validation and editing. Selecting fields for comparison does not remove dependencies between inputs. Passing a selection to validation or editing throws an exception. Keep the selection for reading and comparison. [Validate an existing model](editing.md#validate-an-existing-model)

Validation uses the accessors, row keys and equality policies of the schema. Constraints on computed model properties still apply. Virtual columns added only for display have no model constraints and are skipped. Match violations with read results using `StructureViolation.Paths`, which preserves key types and equality policies.

Generated editors validate by default. Existing `ValidateWith` callbacks remain active. Check `HasInvalidInput` separately because conversion errors defer dependent rules. A successful draft check does not guarantee a successful commit. Rules that need an instance, including custom validation attributes and `IValidatableObject`, run after construction and before saving. Instance errors remain visible until the draft changes or you call `Refresh()`. Use `CommitConfirmedAsync` to accept warnings. It cannot override errors. `TryBuild` remains a construction probe. [Commit and rollback examples](../tests/EditingContracts/DeclaredValidation.cs)

During editing, unchanged original rows with no violations can reuse the last check. Use pure rules and call `Refresh()` if external conditions change. Paste and commit check all rows. Compare `python eng/verify_editing.py --measure` with `python eng/verify_editing.py --measure --validation` to measure repeated Blazor updates after initial rendering.

### Go from a validation message to the input

In the [Blazor editor](../site/Playground/GeneratedEditorDemo.razor), set the end to 10 while the start is 10. Select the end in the error list, then enter 11. The two entries refer to one rule. Both disappear when the interval is valid. In the address table, enter 0 for the floor, close the detail and select the error. The editor returns to that row and reopens the detail. The view resolves translations with `GetMessage`. Use `ProblemText` only to override the text for a particular screen.

In [WinForms and WPF](../examples/DesktopPlayground/Program.cs), pass a current item from `session.Problems` to `StructureGrid.TryReveal(problem)` or `StructureEditor.TryReveal(problem)`. The grid can open a group cell. A false result means the view cannot route this issue, for example when the field is hidden or disabled, the row is filtered out, or the error was corrected. Try another authorized view. Avoid displaying raw diagnostic text for restricted fields.

A preview can reuse the Boolean result of a static rule when its declared inputs match. A failed conversion defers only dependent rules. Use `Refresh()` after an external condition changes. [Validation tests](../tests/EditingContracts/DeclaredValidation.cs) compare each result with an independent full evaluation. Run `dotnet run -c Release --project tests/EditingContracts -f net10.0 -- --measure-validation` to separate the cost of one edited row from a full scan and a 50-row paste.

Use `GenerateStructureValidation` explicitly for row types built in a separate project. Generated editors can validate unchanged rows directly. This applies to sealed, complete scalar rows with a generated editor providing the original value. Rows using only supported standard attributes do not need `GenerateStructureValidation`. Cross-field rules require generated calls for this optimization. On non-key columns, the editor reuses `Required`, `StringLength` and numeric-bound `Range` attributes within one table scan. Custom attributes, `Range` with a type and string bounds, and `IValidatableObject` use the regular validation path. Edited rows use draft values. Paste and save validate every row and compare the constructed values if a factory replaces a row.

## Editing an immutable shipment

Reference the [editing package](editing.md#choose-a-package) in the model project. Add GenerateStructureEdits alongside GenerateStructureSchema. This opt-in generates a separate typed editor. The original read API and its dependencies stay unchanged. See [the model](../examples/EditingDomain/Shipment.cs), [the consumer](../tests/EditingContracts/Program.cs) and [the Blazor view](../site/Playground/EditingDemo.razor).

```csharp
var edit = Shipment.StructureSchema.BeginEdit(shipment);
edit.Batch(fields =>
{
    var row = fields.Parcels.ByKey(7);
    row.Quantity.Set(3);
    row.Price.Set(5.00m);
});
```

Use sealed classes with a matching public constructor, scalar fields, required groups and keyed IReadOnlyList or ImmutableArray rows. Keys are read-only. StructureConstructor selects an overload. A StructureFactory receives the original to preserve hidden state. The generator rejects unsupported shapes with SVGEN002.

One writer serializes changes. Batch is synchronous and rolls back on exceptions in its callback. Changed runs on the notifying thread once per completed batch with writes, including programmatic updates. Dispatch UI work with InvokeAsync and unsubscribe on disposal. Save start and finish also notify. Keep handlers nonthrowing.

Schema equality removes equivalent edits. SetInput retains invalid text separately from the last typed value. TryBuild reconstructs changed branches and accepts a predicate for expected domain exceptions. CommitAsync blocks writes while saving. Return the accepted model to advance the baseline and reacquire field handles. Returning null on conflict, cancellation by exception and failed saves preserve the draft.

[Edit and compare side by side](../site/Playground/ComparisonDemo.razor.cs) keeps the session on the full schema. ByKey(7) identifies the parcel. Check selections saved and restored with SaveSelection and RestoreSelection against the current schema, supported views and permissions. Hidden edits block saving. Invalid input suspends comparison. The reference snapshot is independent of the session baseline. The local file is one line such as 7,12,2,1 for ID, price, quantity and fee, read within the browser. The export names the reference and selected fields.

The [shipment session](../site/Playground/EditingDemo.razor) uses EnableHistory(20) to retain twenty operations. History is off by default. Zero clears and disables it. Undo and Redo restore raw text and row order. A batch or a rectangular paste counts once. A rejected paste leaves history intact. New edits discard redo. Successful save and reload clear both directions. Structural changes include the order vector in snapshots, so choose a capacity appropriate to the table size.

Pass the latest source instance to ObserveExternal. A different reference from Original remains in ExternalUpdate and blocks saving. The host interprets versions and equivalent content. Call ReloadExternal only to discard the draft. To merge manually, keep the chosen values, reload and apply them to fresh Fields. Queue external notifications during a save and check for conflicts at the persistence boundary.

Register an immutable candidate check with ValidateWithAsync and call ValidateAsync. AsyncState.Completed means a response arrived. Errors in Problems block saving and warnings need confirmation. Transport failures set Failed and propagate the exception. Cancellation restores Required. Editing, undo, another check, Refresh and baseline changes supersede old responses. Serialize writes and continuations on the same UI context. Call Refresh if external conditions change and validate again at the persistence boundary. [Regression checks](../tests/EditingContracts/Program.cs)

## Editing a filtered table

[ProductEditor](../examples/EditingDomain/ProductEditor.cs) binds typed fields to cells. A table and a detail view share the draft, including malformed input. Capture both the depot and product keys. Filter and sort those rows with LINQ, compute totals before paging and construct an EditRange from the desired rows and columns. Changing view order leaves the saved order intact. See the [Blazor example](../site/Playground/ProductGrid.razor) and [contract tests](../tests/EditingContracts/Program.cs).

| Mode | Visible | Focus and selection | Table copy | Direct input, paste and save of edits |
|---|---|---|---|---|
| Editable | Yes | Yes | If allowed | Yes |
| ReadOnly | Yes | Yes | If allowed | No |
| Disabled | Yes | No | No | No |
| Hidden | No | No | No | No |

Compose parent and cell policies with Restrict. Refresh the session after external changes. Retain pending values and errors while hidden. Filter summaries and messages before displaying them. ValidateWith supplies synchronous rules for the whole draft, including save authorization. Warnings require explicit confirmation. The application must enforce permissions at the data source, including changes during an asynchronous save. Raw fields are for trusted code. A table copy restriction cannot prevent users from transcribing visible text.

The clipboard uses tab-separated text with doubled quotes and quoted multiline cells. Text resembling a formula is prefixed with an apostrophe. The importer recognizes this escape. Numeric formatting and parsing come from each binding. A selection must match the rectangle exactly. Paste checks all destinations before writing and again after staging the entire candidate. Rejection restores the previous draft without a change event. Keep policy, conversion and validation callbacks pure. Recreate ranges after saving.

In the Playground, express shipping requires an available carrier and reduces the maximum fee from 100 to 10. Selecting a problem reveals its field even on another page. Duplicating a product takes the current values with a fresh key. Paste rejects duplicate destinations and builds one complete candidate for domain validation. Supply an exception predicate to Paste to map expected constructor failures to Invalid. Unexpected exceptions roll back the batch and propagate.

## Generate a Blazor editor

Enable editing on the model and reference Immutive.StructuralView.Blazor in the UI. Load `_content/Immutive.StructuralView.Blazor/editor.css` in the host or supply your own styles. The [minimal and customized examples](../site/Playground/GeneratedEditorDemo.razor) use the same component.

```razor
@using Immutive.StructuralView.Blazor
<StructureEditor Schema="@DeliveryOptions.StructureSchema.Editor()"
                 Value="@initial" OnCommit="@AcceptOptions" />
```

Editor() pairs the schema with the typed session factory. To share a session, supply Session in place of Schema and Value. Generated IEditFields visit fields, groups and tables through the UI-independent IEditVisitor. Use All() to target a column. Session row identities distinguish individual inputs. Reacquire Session.Fields after saving. Return null to reject a save and check for external conflicts at the persistence boundary.

| Model | Default behavior |
|---|---|
| Text and numbers | Text entry without digit grouping. Culture-aware decimal and exponent input |
| Boolean and enum | Checkbox and select. Unknown enum values are retained |
| Flags | Checkboxes for named single bits. Unknown bits survive toggles |
| Date and duration | Date input for DateOnly and round-trip text with ISO date formats |
| Nullable | Unset control. Conversion errors, null and zero remain distinct |
| Required groups and keyed lists | Groups and tables with read-only keys and computed values |
| Other | Unsupported scalar conversions are read-only. Unsupported editable shapes produce SVGEN002 |

EditorLayout controls placement, input components and access. Combine FieldStyle Tab, Group and Order with Columns and Flatten. Templates receive EditorInput with text, validation state and guarded input. Bind Element to the focus target. Convert pairs display units with input conversion. Untouched values retain their precision. Language controls labels and Culture controls value formatting. Actions support English and Japanese. Labels come from the schema and Translate.

Review lists visible fields that differ under schema comparison and structural row operations. Apply visibility rules to derived fields, row keys and messages too. Access and ShowRow control presentation. Authorize saves at the persistence boundary and guard host actions that remove a component or tab. The built-in leave prompt covers Blazor navigation and browser unload.

In [the shipment editor](../site/Playground/GeneratedEditorDemo.razor), choose Review and download the draft HTML report. It includes the same fields and row operations across pages, in the current language and numeric culture, before display rounding. Download requires a nonempty review, valid inputs, no locked changes and copy access to every listed field and row operation. The report does not save or approve the draft.

Drag across inputs or hold Shift and use the arrow keys. Press Ctrl+C, click the top-left destination and press Ctrl+V. For a multi-cell destination, paste the source once starting at the top left, regardless of the selection size. Escape clears the selection. The whole paste fails if it exceeds the current page or includes invalid values or protected cells. Select again after sorting or filtering.

Use Copy or paste a range to select the first and last visible rows (one-based) and columns. Keys and computed columns are excluded. Custom inputs share the same conversion and access rules. Reselect if the session changes while reading the clipboard. Browser clipboard permission is required. Attach validation results with the field’s Problem method to navigate to an input across tabs. Counts distinguish errors from changes.

For flat tables on inactive tabs, PendingRows enumerates rows containing edits or invalid input for counts and review. Custom access, row visibility, validation, outstanding diagnostics, tab overrides and nested tables trigger full evaluation. Run `python eng/verify_editing.py --measure` to compare HTML with full evaluation for 50 and 10,000 rows.

Use `new EditorLayout<Shipment> { PageSize = 50 }` to show 50 rows per page. Zero (the default) shows all rows. Each view tracks its own page. Clipboard row numbers start at 1 on the current page. Reselect the range after navigation. Review, save and reset include other pages. Selecting an error opens its page. The [shipment example](../site/Playground/GeneratedEditorDemo.razor) lets you retry a failed save without losing edits.

For simple tables, the editor scans keys in storage order and builds controls only for the current page and rows with edits or invalid input. Reading keys is linear in the row count. Policies or validation may require full evaluation, but the page still bounds the rendered rows.

## Edit the same shipment on Windows

In a .NET 10 Windows app, reference Immutive.StructuralView.WinForms or Immutive.StructuralView.Wpf for the chosen UI. The [Windows Playground](../examples/DesktopPlayground/Program.cs) hosts both in one window for comparison. Each package depends only on Editing and its transitive dependencies among StructuralView libraries.

Pass the same session to both StructureEditor.Create methods. IEditVisitor enumerates the generated fields. Group and row keys become headings. Scalar fields use text boxes and non-nullable booleans use checkboxes. The session shares invalid input, original values, validation, undo and the save baseline. Each view owns its controls and focus. Use the grid below for rectangular selections.

Update the session, deliver notifications and dispose controls on the same UI thread. Call Refresh on the session when application state changes. Apply visibility rules to derived fields and authorize again at persistence. Dispose both controls when closing the window to unsubscribe.

### Edit a rectangle in a Windows grid

In the [Windows Playground](../examples/DesktopPlayground/Program.cs), `Shipment.StructureFields.Parcels.Source` selects the typed repeat. Pass it to `StructureGrid.Create(session, parcels)` in WinForms or WPF to generate DataGridView or DataGrid columns. RepeatId checks the schema against the session. Use a keyed collection of scalar columns outside any other repeat. A selection that would lose its parent row is rejected.

Finish editing the cell. Select prices and quantities for two rows and press Ctrl+C. Select the first destination price and press Ctrl+V. The source is written once from the top left, regardless of the selection size. Gaps, overflow, protected cells and conversion failures reject the whole paste. Keys and calculated values can be copied with permission but cannot be overwritten. CopySelection returns null when copying is unavailable. PasteSelection returns a PasteResult.

Right-click to copy, paste or select all. Right-clicking outside the selection starts a new selection at that cell. Add, remove or reorder items in `grid.ContextMenuStrip.Items` (WinForms) or `grid.ContextMenu.Items` (WPF). The commands have Name values Copy, Paste and SelectAll. You can also replace the menu. The Windows sample adds a command to reset the shipment.

Rows follow session order. Reselect after moving rows or changing column visibility. Start with small tables because all rows are evaluated. Browser paging does not apply.

### Open details from a group column

The [shipment example](../site/Playground/GeneratedEditorDemo.razor) keeps city, site and floor on each order and shows only city and site in the column. Views without a group column keep their existing layout.

```csharp
var address = Deliveries.StructureFields.Orders.All().ShipTo;
var column = session.GroupColumn(address.Source,
    text => text(address.City) + (text(address.Site) is { } site ? " · " + site : ""));
var layout = new EditorLayout<Deliveries> { GroupColumns = [column] };
```

The text resolver uses formatted inputs for the current row. It returns null for hidden, copy-restricted, malformed or unrelated fields. Avoid reading the raw model separately in the summary callback. Changing the floor counts as a change even when the summary stays the same. A summary has no inverse parser, so the entire clipboard rectangle is rejected if it includes the group column.

Blazor opens details below the table. Use Field to order inputs or replace individual controls. Fields with the same FieldStyle.Group heading appear together with their change and error counts. Changing pages keeps the detail bound to the original order. Closing it returns to the page that now contains that order and focuses its cell. On [Windows](../examples/DesktopPlayground/Program.cs), pass the same columns to StructureGrid.CreateWithGroups to open a separate window. Use groups directly on the row. Tables inside these groups are unsupported.

The detail counts changes since opening separately from session changes. It compares visible inputs by typed value and unconverted text. Returning to the opening value removes the change. A previously hidden input starts counting when visible again. Reopening resets only this count.

Closing the detail keeps the shared draft. Read-only groups allow viewing. Disabling or hiding the group closes the detail. Moving a row preserves its target. Removing the row or starting a save closes the detail. Failed saves retain the draft.

### Share a row query across views

The [orders example](../site/Playground/GeneratedEditorDemo.razor) shares one query between a table and a total. This example selects orders priced at 10 or more, sorts by descending price and groups by quantity.

```csharp
var view = session.RowView(f => f.Orders,
    filter: r => r.Price.Value >= 10m,
    orderBy: r => r.Price.Value, descending: true,
    group: r => r.Quantity.Value == 1 ? "Single" : "Multiple");
var total = view.Rows().Sum(r => r.Fields.Price.Value * r.Fields.Quantity.Value);
var layout = new EditorLayout<Deliveries> { RowViews = [view], PageSize = 50 };
```

Rows captures membership and order across all pages at call time. Ties preserve storage order. Groups appear in order of first occurrence. Fields stay connected to the draft and totals use the last valid value during incomplete input. Read Rows again on the session's Changed event and unsubscribe when the view closes. Removed or superseded fields reject writes after deletion or save.

Filters control presentation. Set access rules separately and only use permitted data for application predicates, headings and totals. Blazor review retains edits outside the filter. Navigating to one temporarily shows all authorized rows in storage order. Range operations target the current page. The [Windows example](../examples/DesktopPlayground/Program.cs) passes the query to CreateView and shows storage order in another grid. Call Refresh on the session after changing external conditions.

## Edit off-screen rows

The [catalog](../site/Playground/VirtualCatalog.razor) uses Blazor Virtualize to create inputs for the viewport. Immutable IDs preserve selection and focus across SKU renames. Replacing a deleted article assigns a new ID. Error navigation and copying include off-screen rows. The sample uses fixed 48 px rows.

The [application index](../examples/EditingDomain/CatalogEditor.cs) updates only the old and new duplicate sets for a rename and only the total for a quantity edit. Replacement, reset and successful save rebuild the index. Keeping field handles for all rows costs memory proportional to row count. [Contract checks](../tests/EditingContracts/Program.cs) compare with a full scan. Measure with `dotnet run -c Release -f net10.0 --project tests/EditingContracts -- --measure-catalog`.

### Edit an existing DLL without modifying the model

The [order adapter](../examples/ReflectionEditing/OrderEditor.cs) calls `StructureSchema.From<Order>("shipment")` once for an [unannotated DLL](../examples/LegacyOrders/Order.cs). It keys lines by Id and keeps each sparse draft in a separate session.

```csharp
var adapter = new OrderEditor((original, lines) => original.Replace(lines));
var edit = adapter.Begin(order);
var row = edit.Fields.ByKey(7);
row.Price.Set(9m);
row.Get<int>("Quantity").Set(3);
```

Runtime selection checks the declared type and excludes keys and calculated values. The adapter checks the line's single public constructor and readonly auto-property backing fields before editing. Review the mapping if a constructor or hidden state is added. An explicit factory receives the original order to preserve the private depot. Metadata alone cannot establish business semantics or verify arbitrary factories.

This application example relies on private field metadata and runtime type resolution. Prefer generated bindings for trimming and Native AOT. Run `dotnet run -c Release -f net10.0 --project tests/EditingContracts -- --measure-reflection` to measure initial resolution and repeated updates of bound fields separately.

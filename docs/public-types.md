# Public types by use case

[日本語](public-types.ja.md) · [All guides](README.md)

**Looking up a member?** Search the API index below and use the XML documentation shipped with [your package version](distribution.md) for its signature and contract. **Choosing an approach?** Start with [a task and its expected result](use-cases.md). The numbers in a grouped row refer to examples for that family of types.

Use the [Playground API index](https://immutive.github.io/StructuralView/docs/public-types/) to find a specific overload, property, attribute or enum value. Try `StructureChangeKind.Reordered` and open `changes`. The driver sees a table while the office checks the hidden notes. A number runs C# in the browser. A name opens a [recorded .NET workflow](workflows.md) with its source and command. You can also [inspect calls from samples and tests](../eng/ApiUsage/README.md).

Search for a type name on this page and look up its numbers in the [use case index](use-cases.md). For example, if you are using `StructureDisplayComparison`, see [case 30](../tests/DisplayContracts/DisplayTree.cs) to find the change behind a display location, or [case 43](../tests/DisplayContracts/DisplayOrder.cs) when only some of the reordered lines are visible.

For task-based instructions, see [selecting fields](selection.md), [saving and restoring selections](restart.md), [display and lookup](display.md) and [rendering tables](rendering.md).

The examples below cover [identifying selected values](#choose-a-field-and-identify-the-result) and [assigning type IDs to a grid](#assign-type-ids-to-a-rectangular-array).

Each public type in `Immutive.StructuralView` appears once, grouped by its primary operation. `<>` indicates one type parameter and `<,>` indicates two. See the [compatibility checks](compatibility.md) for types that the generator adds to the model assembly and for generator diagnostics.

Typical operations by phase include [`Define` and `From`](schema-sources.md), [`Select`, `Read` and `Compare`](selection.md), [`ForDisplay`](display.md), and [`RenderMarkdown` or `WriteJson`](rendering.md).

| Operation | Cases | Public types |
|---|---|---|
| Definition | 01, 39, 46, 50 | `GenerateStructureSchemaAttribute`, `StructureFlags`, `StructureGrid<,>` |
| Definition | 01, 06 | `StructureSchemaIgnoreAttribute`, `StructureSchemaKeyAttribute`, `StructureSchemaMemberIdAttribute`, `StructureSchemaScalarAttribute`, `StructureSchemaStructureAttribute` |
| Definition | 02, 07 | `StructureRules`, `StructureTypeRules<>`, `StructureMemberRules<,>`, `StructureElementRules<,>` |
| Definition | 13, 15, 39 | `StructureSchema`, `StructureSchema<>`, `StructureBuilder<>` |
| Definition | 13, 14, 15 | `StructureDeclaration<>`, `StructureAddedField<>`, `StructureAddedField<,>`, `StructureScalarBuilder<>`, `StructureViewFields<,>` |
| Definition | 12, 16, 41 | `StructureFieldInfo`, `StructureFieldReference`, `StructureFieldKind`, `StructureRepeatKind` |
| Definition | 12, 26, 27 | `StructureFieldContract`, `StructureDefinitionField`, `StructureDefinitionSnapshot`, `StructureDefinitionChangeKind`, `StructureDefinitionDifference` |
| Selection | 16, 17, 18, 19, 48 | `StructureField<,>`, `StructureGroup<,>`, `StructureRepeat<,>`, `StructureSelection<>`, `StructureElementSelection<,>`, `StructureElementSelector` |
| Selection | 23, 24 | `StructureSelectionElement`, `StructureSelectionField`, `StructureSelectionKey`, `StructureSelectionKind`, `StructureSelectionParts` |
| Selection | 25 | `StructureSelectionError`, `StructureSelectionRestoreException` |
| Evaluation | 08, 20 | `StructureValue`, `StructureValueStatus` |
| Evaluation | 21, 22, 47 | `StructureReportValue<>`, `StructureReportValue<>.Error`, `StructureReportValue<>.Text`, `StructureReportValue<>.Unavailable`, `StructureReportValue<>.Value` |
| Evaluation | 08, 09, 40, 41 | `StructureTree`, `StructureNode`, `StructureNodeKind`, `StructureGroupKind` |
| Evaluation | 09, 10, 11 | `StructurePath`, `StructurePathSegment`, `StructurePathSegmentKind` |
| Comparison | 03, 05, 09, 42 | `StructureComparison`, `StructureChange`, `StructureChangeKind`, `StructureCollectionPolicyChange` |
| Comparison | 04, 38, 42 | `IStructureChangeVisitor`, `IStructureValueVisitor`, `StructureVisitPath` |
| Display | 11, 28 | `StructureDisplayAttribute`, `StructureDisplayNameAttribute`, `StructureDisplayOrderAttribute`, `StructureDisplayKey`, `StructureCollectionDisplay` |
| Display | 28, 33 | `StructureDisplayResourceAttribute`, `StructureDisplayResourceKeyAttribute`, `StructureResourceKey` |
| Display | 29, 32, 34 | `StructureStyle`, `StructureItemStyle`, `StructureSide` |
| Display | 29, 30, 31, 43, 49 | `StructureDisplayTree`, `StructureDisplayNode`, `StructureDisplayRole`, `StructureDisplayComparison`, `StructureDisplayChange`, `StructureChangeVisibility` |
| Output | 35, 36, 44 | `StructureLayout`, `StructureLayout.Flat`, `StructureLayout.Grouped`, `StructureLayout.Tree`, `StructureTableShape` |
| Output | 36, 37, 44, 45 | `StructureComparisonOrder`, `StructureLabels` |

During [verification](verification.md), an application referencing the newly built package calls `GetExportedTypes()`. The check detects added, missing or duplicate types and missing use case mappings. Each type in a row relates to at least one of the listed cases. The table and execution records alone cannot establish whether tests adequately cover every method or input.

## Choose a field and identify the result

- If the field is known at compile time, start with the [generated order fields](selection.md#select-fields-from-the-order-tree). The compiler checks the key type and catches a [condition from another list](filters.md). In a [field picker](selection.md#let-users-choose-fields-at-runtime), keep the schema and field IDs together with `StructureFieldInfo.Reference` (development build). Convert user input to the declared `KeyType` before calling `StructureElementSelector.ByKey`.
- Compare [logical locations](tree.md#find-a-unit-price-starting-at-a-line) with `StructurePath.Equals`. It uses the key matching rules. The `==` operator on paths and `Equals` on individual segments, nodes and changes compare references. An index and an integer key can both appear as `[7]` in a string.
- In a [dictionary](keys.md#select-dictionary-keys-to-detect-added-and-removed-products), `Key("A")` requests the key and `ByKey("A")` selects its value. For a price list, the key and price share a path. When present, `StructureValue.IsMapKey` identifies the key. When the entry is missing, both results have status `Missing` and the same parent path. Match each result to its request by `SelectionIndex` as in the [price list example](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs).
- For [flags](generated-shapes.md#delivery-options), `All()` selects every set bit and can be saved. You can also save a [single bit by its enum key](keys.md).

## Assign type IDs to a rectangular array

When saving a definition with `ExportStructure`, give each distinct CLR type a stable ID. `Type.Name` can coincide for generic types with different arguments. In [`CheckGridTypeIds`](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs), an `int[,]` inventory grid needs three IDs. The application recognizes quantities as `int`, coordinates as `IReadOnlyList<int>` and the lower bound and length of each dimension as `IReadOnlyList<(int LowerBound, int Length)>`. It assigns `quantity`, `coordinate` and `shape` respectively.

This mapping is specific to that model. Give any additional types that implement the same interfaces their own IDs. The example compares the saved definition with generated, handwritten and reflection schemas, then restores a selection and reads the quantity 6 at coordinate `(0, 1)`.

To check a contract after a package change, [compare the versions](compatibility.md).

# Upgrade from v0.1.0 to v0.2.0

[日本語](upgrade-0.2.ja.md) · [All guides](README.md)

**Historical migration, v0.1 → v0.2.** For v0.4, read these source changes and continue with [changes since v0.2](compatibility.md#upgrade-from-v020). These instructions document a particular version pair. They do not establish a mandatory intermediate installation or verify a direct v0.1 → v0.4 upgrade. Test a copy of your settings.

Download `Immutive.StructuralView.0.2.0.nupkg` from the [v0.2.0 release](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0). Place the unopened package in a local NuGet source. Use version `0.2.0` for the model project and its consumers. The schema specifies how to read data. A tree contains the results of reading one input.

## Update the model and callers

| v0.1.0 | v0.2.0 |
|---|---|
| `[GenerateStructureView("orders")]` | `[GenerateStructureSchema("orders")]` |
| `Order.StructureView`, or `OrderStructure.View` on a name conflict | `Order.StructureSchema`, or `OrderStructure.Schema` on a name conflict |
| `StructureView<T>`, `StructureView.From<T>`, `StructureView.Define<T>` | `StructureSchema<T>`, `StructureSchema.From<T>`, `StructureSchema.Define<T>` |
| `StructureResult` | `StructureTree` |
| `ViewId`, `ParentViewId` | `SchemaId`, `ParentSchemaId` |
| `Field`, `Group`, `Repeat` to look up fields by member IDs on a schema | `GetField`, `GetGroup`, `GetRepeat`. The builder still registers fields with `Group` and `Repeat` |
| `Group(..., view: child)` | `Group(..., schema: child)` |
| `StructureKey`, `StructureId`, `StructureIgnore` | `StructureSchemaKey`, `StructureSchemaMemberId`, `StructureSchemaIgnore` |
| `StructureLabel`, `StructureOrder` | `StructureDisplayName`, `StructureDisplayOrder` |

The namespace remains `Immutive.StructuralView`. Keep using `Order.StructureFields`, `Read`, `Compare` and the standard `Display` and `DisplayFormat` attributes. Rebuild the model and all callers together. See the [order model](https://github.com/Immutive/StructuralView/blob/v0.2.0/tests/OrderExample/Order.cs) and [comparison code](https://github.com/Immutive/StructuralView/blob/v0.2.0/examples/OrderReview/Program.cs) for this release.

## Update display settings

| v0.1.0 | v0.2.0 |
|---|---|
| `Layout = StructureLayout.Auto` | Omit `Layout` or set `Layout = null` |
| `Layout = StructureLayout.Tree` | `Layout = new StructureLayout.Tree()` |
| `Layout = StructureLayout.Flat` | `Layout = new StructureLayout.Flat()` |
| `Layout = StructureLayout.Grouped` | `Layout = new StructureLayout.Grouped()` |
| `UseFullPath = false` on the style | Set it on the table layout. For example, use `Layout = new StructureLayout.Flat { UseFullPath = false }` for a flat table |

Render the same comparison in [several layouts](https://github.com/Immutive/StructuralView/blob/v0.2.0/examples/OrderReview/tables.md). For a custom UI, use `ForDisplay(style)`.

## Restore saved settings

1. Keep the previous definition and selection. The JSON still uses names such as `viewId`. Leave them untouched when you rename the C# members.
2. Compare the saved definition with the current `ExportStructure` result to find type changes and removed fields. Format 1 definitions lack matching rule IDs.
3. Call `RestoreSelection`. Format 1 scalar selections and `ByIndex` can be checked against the current definition. **If a format 1 selection contains `ByKey` or `All`, restore rejects the entire selection** because it cannot verify the previous matching rules. Handle `ArgumentException` and select the fields again using the current schema.
4. Check the result, then use `SaveSelection` to write format 2 settings. Update `policyId` in the app whenever key matching changes.

v0.1.0 cannot read format 2 definitions or selections. If you still need to open the settings in v0.1.0, keep the originals and save the new settings separately.

[Line matching and restore requirements](keys.md#restore-a-saved-selection) · [Upgrade beyond v0.2.0](compatibility.md#upgrade-from-v020)

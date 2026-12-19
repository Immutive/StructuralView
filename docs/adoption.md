# Is StructuralView a fit for my app?

[日本語](adoption.ja.md) · [All guides](README.md)

If your reports and change history share fields, try [producing both in two languages](quick-start.md) with the released package. For a one-off lookup, a direct property or a LINQ query is often enough.

See [which examples support your goals](design.md#business-problems-and-adoption-goals) and [what the application handles](design.md#library-and-application-responsibilities).

**Check your project first.** v0.4.0 ships a `net10.0` library. A .NET 8 or .NET Framework project cannot reference it directly, even with a newer SDK. We test .NET 10 and 11. For generated fields, build the model with C# 14 or later. For an external type, [compare reflection and explicit getters](schema-sources.md) and check the deployment constraints. [Installation requirements](overview.md)

| What you need | What to try |
|---|---|
| Map an order to a DTO | Use a constructor or mapper if all you need is a different shape. |
| List changed values | A diff tool may be enough. Check how it matches items after a move. |
| Keep matching rules consistent across views | [Move a line](https://immutive.github.io/StructuralView/playground/?case=48&value=50), then [reuse a comparison](concepts.md). |
| Hide a field on screen and keep it in a review | [Compare selection and display](display.md). Enforce access control before exposing data. |
| Let people reopen their own reports | [Save field selections](restart.md) and test upgrades with real saved settings. |
| Track edits to a live object | Capture immutable, acyclic snapshots first. StructuralView cannot reconstruct earlier values from a mutated instance. |

## What changes when the rule changes?

Suppose a sales report must now follow a line by ID after a reorder. If each consumer chooses a line independently, check the screen, report and audit log for positional lookups. A shared C# function can already centralize that rule.

StructuralView lets the three consumers share a typed selection. Pick `Lines.ByKey(7)` once. Read the current price for the screen, render the report and inspect changes for the audit log. When the matching rule changes, update the shared definition and test all three outputs. If the meaning of a saved key changes, [review saved selections](compatibility.md) too.

## Can I use my existing model?

The input and everything reachable from it must stay immutable. Unchanged branches can be shared. Choose stable keys and side-effect-free getters. [See an update that shares data](../tests/ChangeReuse/ImmutableInputs.cs)

For a model you can annotate, start with the generator. A [handwritten definition](views.md) works for third-party types. The [reflection examples](views.md) require runtime type metadata and dynamic code generation.

## How can we decide as a team?

1. **Try a copy.** Add the [released package](overview.md#install-the-published-version) to a separate app. Follow the [matching tutorial](package-usage.md) to compare by ID and restore a selection.
2. **Check one report in parallel.** Keep the current output. Feed both implementations the same two snapshots. Check the IDs, changed values and omissions for a move, a deletion and a hidden charge.
3. **Measure the cost.** Compare elapsed time and allocations on representative data. Separate building the schema from reusing it. Check the [measurements](../benchmarks/README.md) and [comparison conditions](../benchmarks/Competitors/README.md) before extrapolating.
4. **Keep a way back.** Switch one report at a time. Preserve the old settings and reader until the new results are accepted. If they differ, keep serving the original report and retain the failing example as a test.

## What can we rely on?

The project uses the [MIT license](../LICENSE). During v0, check the [upgrade guide](compatibility.md) before changing versions. Pin the package and test your saved selections. Review the [verification scope and limits](assurance.md) and [open decisions](https://github.com/Immutive/StructuralView/issues/16) with the team.

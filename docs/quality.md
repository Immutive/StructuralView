# Test comparison order and display rules

[日本語](quality.ja.md) · [All guides](README.md)

Alongside the [use case tests](use-cases.md), check results against independently computed expectations and confirm that the tests detect deliberately introduced mistakes. These checks assume [immutable inputs](design.md).

| Evidence | What it establishes | Check separately |
|---|---|---|
| Mathematical model | A property under the model's assumptions | Agreement with C# on inputs beyond the finite check |
| Generated inputs | The property held for the cases run | Domain-specific keys, equality and immutable snapshots |
| Mutation tests | Which deliberate faults the tests detected | Surviving mutations and faults outside those edits |

For example, suppose the lines in an order change from A, B, C to A, C, B. The comparison reports one reorder.

| Lines hidden on screen | Order of lines visible on both sides | Reorder visibility |
|---|---|---|
| None | A, B, C → A, C, B | Visible |
| A before the change | B, C → C, B | Partially visible |
| A on both sides | B, C → C, B | Partially visible |
| B before the change | A, C → A, C | Hidden |

The [test inputs](../eng/qa/Orders.cs) and [expected results](../eng/qa/MutationChecks.cs) use keys 0, 1 and 2 for A, B and C. If A is hidden on either side, two of the three matched lines are visible on both sides. Using only the lines shown on screen as the denominator gives the wrong classification. In the last example A and C remain in the same order, so the display conceals the reorder. See [how to inspect both sides of the display](display.md).

## Properties checked with generated inputs

The [FsCheck tests](../eng/qa/QualityProperties.cs) use the same replay seed `123,457` on .NET 10 and 11 to generate 144 cases per runtime. When a property fails, the test shrinks the input array to find a smaller reproduction. Cases combine price lists, ordered lines, nullable children and special floating-point values.

- Compare values, logical paths and change kinds from generated and reflection-based schemas. Check both directions of comparison and reuse of previously read trees. Variants cover composite keys, positional matching and treating a group as a scalar.
- Change the number formatting culture or hide items on one side. Confirm that changes and their logical positions remain intact. Recover the source path from the display and reconstruct it from an ancestor path and a relative path.
- In the [generator checks](../eng/qa/GeneratorChecks.cs), edit a key declaration using the same Roslyn driver. Check the diagnostic for an invalid declaration and verify that generation succeeds after the correction.

`coverage` runs all tests in this project. On both runtimes, the TRX must contain the expected test records. The XPlat Cobertura report must show executed lines and branches in the runtime library and the generator. The [summary script](../eng/qa/coverage_summary.py) lists files with many uncovered branches in `summary.md`. These numbers apply to this test project. The other examples have separate checks.

The [tests of the verification tools](../eng/qa/test_quality.py) check that missing targets or execution records cause failures. The [visibility sensitivity check](../eng/qa/sensitivity.py) copies the source into a temporary directory. It deliberately uses the visible line count on the before screen as the denominator. Only the two cases that hide A on the before screen should fail. The other four must pass, on both .NET 10 and 11. Build errors and unrelated failures do not count as detection. The `sensitivity` directory holds the results from the modified copy.

## Compare a mathematical model with C#

`formal` uses Dafny 4.11.0 and Z3 4.12.1. The runner checks the SHA-256 of the solver download, looks for explicit proof bypasses, runs Dafny verification and audit, then compiles the models to generate the expected results.

| Rule | What the proof covers | Expected cases passed to C# |
|---|---|---|
| [Reordering](../eng/qa/formal/Reordered.dfy) | Whether the original positions of keys present on both sides are strictly increasing | 65 permutations of subsets of four positions without repetition |
| [Matching](../eng/qa/formal/KeyedProjection.dfy) | Removed, matched and added sets are disjoint and reconstruct the original sets | 16 permutations of subsets of three keys on each side, giving 256 combinations |
| [Visibility](../eng/qa/formal/KeyedProjection.dfy) | Whether the matches visible on both sides contain an inversion and whether all matches are visible | 81 permutations of subsets of three or four positions |

The [comparison tests](../eng/qa/OracleChecks.cs) independently check the count and content of expected cases and compare them with the public API. The [sparse position tests](../tests/StructuralView.EngineRegression/SparsePositions.cs) check original positions, values and change kinds for 256 pairs with positions omitted independently on each side. A standard `dotnet test` computes a finite set of expectations in C#. The `formal` check also requires files generated in that run.

Each integer key stands for keys treated as equal by the application. The proofs cover the mathematical models. The tests check agreement between C# and those models only for the finite inputs above. Comparer correctness and display transformations need separate tests.

## Find mutations that escape detection

`mutation` uses [Stryker.NET 5.2.0](../eng/qa/mutation.py) to modify parts of argument validation, key matching, reorder detection, change enumeration and display visibility. Each mutant runs the same small suite on .NET 10, with coverage-based test selection disabled. The checks require at least one executed mutant per target. The tests must detect removal of either null check and catch additions or removals misclassified as a group replacement. In the sequence A, B, C → C, B, A, detecting a second inversion must preserve the first one. The check fails if a mutation that cancels them out survives.

Consult `summary.md` and the JSON and HTML reports to distinguish surviving mutants from compile failures and timeouts. A mutant may preserve behavior. For example, elements matched by unique keys cannot share an original position. Replacing `<` with `<=` when comparing the next position with the previous maximum leaves the inversion decision unchanged. When an input demonstrates a behavioral difference, add it to the regular regression tests too.

## Run the checks

Start at the repository root with the same SDKs as [standard verification](verification.md). [Checks.csproj](../eng/qa/Checks.csproj) references the test packages. They add no runtime dependencies to the distributed library.

```sh
dotnet test eng/qa/Checks.csproj -c Release -warnaserror
```

On Linux x64, you can run the following checks separately. Tools are downloaded into temporary directories. Formal verification also uses curl and .NET 8 reference assemblies. To match [CI](../.github/workflows/verify.yml), install the .NET 8 SDK too. Use separate checkouts for concurrent runs because these checks work on DLLs in the same build directories.

```sh
python3 eng/qa/check.py coverage
python3 eng/qa/check.py formal
python3 eng/qa/check.py mutation
```

The [runner](../eng/qa/check.py) creates a fresh directory under `artifacts/qa/<check>/` for every run and prints its location.

For a release candidate, [check the evidence from the corresponding run](assurance.md).

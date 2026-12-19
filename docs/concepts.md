# Build multiple views of immutable data

[日本語](concepts.ja.md) · [All guides](README.md) · [Online guides](https://immutive.github.io/StructuralView/docs/concepts/)

Suppose you need a complete change history but only want to show some changes on screen. Keep one pair of immutable snapshots. Choose what to display from the same comparison without creating a second model for the screen.

Try it with an order. Line 7 now costs 50 instead of 100. Its quantity doubled. Does the customer pay less for that line? Select the subtotal to find out.

The table compares three selected fields at most. Line 7’s unit price changes, its subtotal stays at 100 and shipping changes if included. Quantity goes from 1 to 2 and feeds the subtotal. We did not select it separately. [Comparing the whole schema](quick-start.md) also checks fields outside this selection.

| Shipping | Changes | Hidden changes | Unit price | Subtotal |
|---|---:|---:|---|---|
| Leave out | 1 | 0 | 100 → 50 | 100 → 100 |
| Include | 2 | 0 | 100 → 50 | 100 → 100 |
| Hide in report | 2 | 1 | 100 → 50 | 100 → 100 |

[Edit the order](https://immutive.github.io/StructuralView/playground/) · [C# behind the diagram](../site/OrderSample/Tour.cs)

<a id="what-stays-the-same-when-you-add-a-line"></a>

## Does adding an element change the schema?

The **schema** is a tree. An order has shipping and a collection of lines. Each line has an ID, a unit price and a quantity. Define that branch once, even for an empty order. The ID tells the comparison which lines match.

Add line 8 ahead of line 7 in the second snapshot. Only the data grows. The **selection** follows line 7 by key, so its comparison stays the same. [Try matching by position](keys.md)

<a id="where-does-the-subtotal-come-from"></a>

## How can I show a calculation without changing the model?

Add a pricing branch with a subtotal to the schema and select it. The stored line still has its original three fields. The new branch calculates 100 × 1 before and 50 × 2 after. [Extend an existing model](extensions.md)

## Can I hide a change and still count it?

Shipping rose from 1,200.00 to 1,500.50. Leave it out with `Select` to skip reading its value. Include it and hide it with `ForDisplay` to keep the change in the comparison. The original values are still available to the caller. [Try both in C#](https://immutive.github.io/StructuralView/playground/?case=49&value=50)

Switch between a tree and a table. Rows and columns belong to the output. The same comparison also supplies the [report formats](rendering.md). Report JSON describes the display. Use [saved selections](restart.md) to reopen a choice of fields.

For a device monitor, replace the line ID with a device ID and the price with a reading. Switching views still tracks the same device.

[Track elements by ID in C#](package-usage.md) · [See the design rules](design.md) · [Decide whether it fits](adoption.md)

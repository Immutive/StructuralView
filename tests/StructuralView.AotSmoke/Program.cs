using System.Runtime.CompilerServices;
using Immutive.StructuralView;

if (RuntimeFeature.IsDynamicCodeSupported)
    throw new InvalidOperationException("Run the published Native AOT executable.");

OrderDisplay.Run(Cart.StructureView, Cart.StructureFields.Lines.Source);
var source = AotReport.StructureView;
var items = AotReport.StructureFields.Items;
var selected = source.Select(items.ByKey(7).Price);
var before = new AotReport([new AotItem(7, 10), new AotItem(8, 20)]);
var after = new AotReport([new AotItem(8, 20), new AotItem(7, 11)]);
var restored = source.RestoreSelection(selected.SaveSelection());
if (!Equals(restored.Read(after).Values.Single().Value, 11d))
    throw new InvalidOperationException("Unexpected saved selection.");
var comparison = selected.Compare(before, after);
if (comparison.Changes.Count() != 1 || !comparison.RenderMarkdown().Contains("11", StringComparison.Ordinal))
    throw new InvalidOperationException("Unexpected generated comparison.");

var visitor = new Sum();
if (!selected.VisitValues(after, ref visitor) || visitor.Value != 11)
    throw new InvalidOperationException("Unexpected typed visitor result.");

// The complete view exercises typed rows/columns; a selected view can use the
// ordinary tree walker and therefore does not cover the same AOT dispatch.
var allValues = new Sum();
if (!source.VisitValues(after, ref allValues) || allValues.Value != 31)
    throw new InvalidOperationException("Unexpected full typed visitor result.");
var changes = new ChangeCount();
if (!source.VisitChanges(before, after, ref changes) || changes.Modified != 1 || changes.Reordered != 1)
    throw new InvalidOperationException("Unexpected full change visitor result.");

StructureField<AotItem, double> doubled = null!;
var explicitView = StructureView.Define<AotItem>("explicit", builder => doubled = builder.Scalar("doubled", p => p.Price * 2));
if (!Equals(explicitView.Select(doubled).Read(new(7, 4)).Values.Single().Value, 8d))
    throw new InvalidOperationException("Unexpected explicit definition.");
var lines = AotInvoice.StructureFields.Lines;
var keyed = AotInvoice.StructureView.WithKey(lines.Source, lines.Id, policyId: "invoice-line");
var price = keyed.Repeat(lines.Source).ByKey(7).Get(lines.Price);
var saved = keyed.Select(price).SaveSelection();
if (keyed.RestoreSelection(saved).Read(new([new(8, 20), new(7, 11)])).Values.Single().Value is not 11d)
    throw new InvalidOperationException("Unexpected transformed definition.");
var discounts = AotDiscounts.StructureView;
var discount = discounts.Select(AotDiscounts.StructureFields.Discounts.ByIndex(1));
var updated = new AotDiscounts([10, 21]);
var old = new AotDiscounts([9, 20]);
if (discounts.Compare(old, updated).Changes.Count() != 2 ||
    discounts.RestoreSelection(discount.SaveSelection()).Compare(old, updated).Changes.Single().Path[1].Index != 1)
    throw new InvalidOperationException("Unexpected scalar array selection.");
var typed = new ChangeCount();
if (!discounts.VisitChanges(old, updated, ref typed) || typed.Modified != 2)
    throw new InvalidOperationException("Unexpected scalar array visitor result.");

Console.WriteLine("Native AOT: generated + explicit + keyed selection + comparison + selected/full visitors PASS");


[GenerateStructureView("aot-invoice")]
public sealed record AotInvoice(IReadOnlyList<AotLine> Lines);
public sealed record AotLine(int Id, double Price);

[GenerateStructureView("aot-report")]
public sealed record AotReport(IReadOnlyList<AotItem> Items);
public sealed record AotItem([property: StructureKey] int Id, double Price);

[GenerateStructureView("aot-discounts")]
public sealed record AotDiscounts(int[] Discounts);

internal struct Sum : IStructureValueVisitor
{
    internal double Value;
    bool IStructureValueVisitor.Value<TValue>(in StructureVisitPath path, TValue value)
    {
        if (typeof(TValue) == typeof(double)) Value += Unsafe.As<TValue, double>(ref value);
        return true;
    }
}

internal struct ChangeCount : IStructureChangeVisitor
{
    internal int Modified;
    internal int Reordered;
    bool IStructureChangeVisitor.Modified<TValue>(in StructureVisitPath path, TValue before, TValue after)
    {
        Modified++;
        return true;
    }
    bool IStructureChangeVisitor.Structural(StructureChange change)
    {
        if (change.Kind != StructureChangeKind.Reordered)
            throw new InvalidOperationException("Unexpected structural change.");
        Reordered++;
        return true;
    }
}

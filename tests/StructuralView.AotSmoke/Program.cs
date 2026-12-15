using System.Runtime.CompilerServices;
using Immutive.StructuralView;
using OrderFlow;

if (RuntimeFeature.IsDynamicCodeSupported)
    throw new InvalidOperationException("Run the published Native AOT executable.");

OrderArrays.SequenceExample.Check();
OrderExample.Run(Cart.StructureSchema, Cart.StructureFields.Lines.Source);

var source = AotReport.StructureSchema;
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

var style = new StructureStyle { Culture = System.Globalization.CultureInfo.InvariantCulture, NumberFormat = "F1" };
StructureDisplayTree display = restored.Read(after).ForDisplay(style);
var screen = comparison.ForDisplay(style);
var amount = screen.After.Values.Single();
if (display.Values.Single().Text != "11.0" || amount.Text != "11.0" ||
    screen.GetCounterpart(amount)?.Text != "10.0" || amount.GetSourcePath() is not [_, { Key: 7 }, _])
    throw new InvalidOperationException("Unexpected Native AOT display tree.");

var lines = AotInvoice.StructureFields.Lines;
var keyed = AotInvoice.StructureSchema.WithKey(lines.Source, lines.Id, policyId: "invoice-line");
var price = keyed.GetRepeat(lines.Source).ByKey(7).Get(lines.Price);
var saved = keyed.Select(price).SaveSelection();
if (keyed.RestoreSelection(saved).Read(new([new(8, 20), new(7, 11)])).Values.Single().Value is not 11d)
    throw new InvalidOperationException("Unexpected transformed definition.");

var changed = keyed.Transform(lines, line => line.Without(lines.Price)
    .Extend(b => b.Scalar("Tax", item => item.Price / 10)));
var changedLines = changed.GetRepeat(lines.Source);
var tax = changedLines.Element.GetField<double>("Tax");
var selection = changed.Select(changedLines.ByKey(7).Get(tax));
if (changed.RestoreSelection(selection.SaveSelection()).Read(new([new(8, 20), new(7, 10)]))
        .Values.Single().Value is not 1d)
    throw new InvalidOperationException("Unexpected AOT transformation.");

var visitor = new Sum();
if (!selected.VisitValues(after, ref visitor) || visitor.Value != 11)
    throw new InvalidOperationException("Unexpected typed visitor result.");

// The complete schema exercises typed rows/columns; a selected schema can use the
// ordinary tree walker and therefore does not cover the same AOT dispatch.
var allValues = new Sum();
if (!source.VisitValues(after, ref allValues) || allValues.Value != 31)
    throw new InvalidOperationException("Unexpected full typed visitor result.");
var changes = new ChangeCount();
if (!source.VisitChanges(before, after, ref changes) || changes.Modified != 1 || changes.Reordered != 1)
    throw new InvalidOperationException("Unexpected full change visitor result.");

// 位置で照合する配列のループを、利用側のアセンブリに生成したコードから実行する。
var batch = AotBatch.StructureSchema;
var current = new AotBatch([new(7, 11), new(8, 20)]);
var total = new Sum();
var changedRows = new ChangeCount();
if (!batch.VisitValues(current, ref total) || total.Value != 31 ||
    !batch.VisitChanges(new([new(7, 10), new(8, 20)]), current, ref changedRows) || changedRows.Modified != 1)
    throw new InvalidOperationException("Unexpected array visitor result.");

StructureField<AotItem, double> doubled = null!;
var explicitSchema = StructureSchema.Define<AotItem>("explicit", builder => doubled = builder.Scalar("doubled", p => p.Price * 2));
if (!Equals(explicitSchema.Select(doubled).Read(new(7, 4)).Values.Single().Value, 8d))
    throw new InvalidOperationException("Unexpected explicit definition.");
Console.WriteLine("Native AOT: generated + explicit + keyed selection + comparison + selected/full visitors PASS");

[GenerateStructureSchema("aot-report")]
public sealed record AotReport(IReadOnlyList<AotItem> Items);
public sealed record AotItem([property: StructureSchemaKey] int Id, double Price);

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

using Immutive.StructuralView;

var schema = Parcel.StructureSchema;
var fields = Parcel.StructureFields;
int calls = 0;
var withDiagonal = schema.WithCalculation("Diagonal", "diagonal/v1",
    values => { Interlocked.Increment(ref calls); return Math.Sqrt(values[0] * values[0] + values[1] * values[1]); },
    fields.Width, fields.Height);
var diagonal = withDiagonal.Field<double>("Diagonal");
var projected = withDiagonal.Select(fields.Width, diagonal);
var before = new Parcel(3, 4);
var after = new Parcel(6, 8);
var comparison = projected.Compare(before, after);
Check(calls == 0 && before.Reads == 0 && after.Reads == 0);
Check(comparison.Changes.Count() == 2);
Check(comparison.Before.Values.Select(x => x.Value).SequenceEqual([3d, 5d]));
Check(comparison.After.Values.Select(x => x.Value).SequenceEqual([6d, 10d]));
Check(calls == 2 && before.Reads == 2 && after.Reads == 2);

var parcels = StructureSchema.Define<Shipment>("shipping",
    b => b.Repeat("Items", p => p.Items, withDiagonal));
var shipment = parcels.Read(new([before, after]));
Check(shipment.Values.Count() == 6);
Check(calls == 4 && before.Reads == 4 && after.Reads == 4);
Console.WriteLine("PASS TypedComputation");

static void Check(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? assertion = null)
{
    if (!ok) throw new InvalidOperationException(assertion);
}

[GenerateStructureSchema("parcel")]
internal sealed class Parcel(double width, double height)
{
    [StructureSchemaIgnore] public int Reads;
    public double Width { get { Interlocked.Increment(ref Reads); return width; } }
    public double Height { get { Interlocked.Increment(ref Reads); return height; } }
}

internal sealed record Shipment(Parcel[] Items);

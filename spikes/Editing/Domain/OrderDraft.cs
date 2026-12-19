using Immutive.StructuralView.Editing;

namespace OrderExample;

// The application owns this boundary. Generated types stay internal.
// アプリが公開範囲を決め、生成型は内部に保つ。
public sealed class OrderDraft
{
    public Func<Table> Lines { get; }
    public Func<Order> Build { get; }
    public Action<Line> Add { get; }
    public Action Reset { get; }

    public OrderDraft(Order original)
    {
        var edit = Order.StructureSchema.BeginEdit(original);
        Lines = () => edit.Fields.Describe(original).OfType<Table>().Single();
        Add = edit.Fields.Lines.Add;
        Reset = edit.Revert;
        Build = () => edit.TryBuild(out var result, out var error) ? result : throw error!;
    }
}

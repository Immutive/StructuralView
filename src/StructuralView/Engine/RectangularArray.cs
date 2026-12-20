using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Axis = (int LowerBound, int Length);

namespace Immutive.StructuralView.Engine;

internal static class RectangularArray
{
    private static readonly PathSegment.Member Shape = new("Shape");
    private static readonly PathSegment.Member Cells = new("Cells");
    private static readonly ImmutableArray<PathSegment.Member> Members = [Shape, Cells];

    internal static CatalogShape Describe(Type type, Func<CatalogShape> item) =>
        new(type, CatalogKind.Object, [
            new(Shape, static () => new(typeof(ResultArray<Axis>), CatalogKind.Scalar)),
            new(Cells, () => new(type, CatalogKind.Map, KeyType: typeof(ResultArray<int>), Element: item,
                Rows: ReadCells), Read: static input => input)
        ]);

    private static IEnumerable<(PathSegment, object?)> ReadCells(object input)
    {
        var array = (Array)input;
        var coordinates = new Coordinates(array);
        int index = 0;
        foreach (var cell in array) yield return (coordinates.KeyAt(index++), cell);
    }

    internal static StructureNode InspectStructure<T>(Type type, Array array, PathSegment segment, ScalarBinding<T>? scalar,
        Func<object?, PathSegment, StructureNode> inspect)
    {
        return StructureNode.Group.DeferredObject(segment, Members, i =>
            i == 0 ? DescribeShape(array) : InspectCells(), type);

        StructureNode InspectCells()
        {
            var coordinates = new Coordinates(array);
            Func<int,T> read = Reader<T>(array);
            var slots = new ElementSlots<T>(read);
            if (scalar is not null)
            {
                var values = new TypedScalarSequence<T>(array.Length, read, scalar, coordinates);
                return StructureNode.Group.DeferredScalars(Cells, values, type,
                    scalar.ExplicitScalarPolicy, coordinates, slots);
            }
            return StructureNode.Group.DeferredCells(Cells, coordinates,
                i => inspect(read(i), coordinates.KeyAt(i)), type, slots);
        }
    }

    private static StructureNode DescribeShape(Array array)
    {
        var axes = ImmutableArray.CreateBuilder<Axis>(array.Rank);
        for (int i = 0; i < array.Rank; i++) axes.Add((array.GetLowerBound(i), array.GetLength(i)));
        return new StructureNode.Scalar(Shape, new ResultArray<Axis>(axes.MoveToImmutable()),
            InspectionEquality<ResultArray<Axis>>.Default, standardFormatter: static (value, culture) =>
                string.Join(" × ", ((ResultArray<Axis>)value!).Select(axis =>
                    string.Create(culture, $"[{axis.LowerBound}..{(long)axis.LowerBound + axis.Length})"))));
    }

    // The CLR stores the rightmost dimension contiguously. Use typed reads
    // for matrices and cubes, including arrays with non-zero lower bounds.
    private static Func<int,T> Reader<T>(Array source)
    {
        if (source is T[,] matrix)
        {
            int row = matrix.GetLowerBound(0), column = matrix.GetLowerBound(1), width = matrix.GetLength(1);
            return i => matrix[row + i / width, column + i % width];
        }
        if (source is T[,,] cube)
        {
            int x = cube.GetLowerBound(0), y = cube.GetLowerBound(1), z = cube.GetLowerBound(2);
            int height = cube.GetLength(1), width = cube.GetLength(2);
            return i => cube[x + i / width / height, y + i / width % height, z + i % width];
        }
        return i => (T)source.GetValue(Indices(source, i))!;
    }

    private static int[] Indices(Array array, int slot)
    {
        var indices = new int[array.Rank];
        for (int i = indices.Length - 1; i >= 0; i--)
        {
            int length = array.GetLength(i);
            indices[i] = array.GetLowerBound(i) + slot % length;
            slot /= length;
        }
        return indices;
    }

    private sealed class Coordinates(Array source) : IKeySlots
    {
        private static readonly ScalarMetadata Metadata = new(
            InspectionEquality<ResultArray<int>>.Default, null, FormatCoordinate);
        private readonly DeferredInspectionList<PathSegment.Key> keys = new(source.Length, i =>
            new(new ResultArray<int>(ImmutableCollectionsMarshal.AsImmutableArray(Indices(source, i))),
                Metadata));

        private static string FormatCoordinate(object? value, CultureInfo culture) =>
            string.Join(",", ((ResultArray<int>)value!).Select(index => index.ToString(culture)));

        private Array Source => source;
        public int Count => keys.Count;
        public IInspectionEquality Policy => InspectionEquality<ResultArray<int>>.Default;
        public PathSegment.Key KeyAt(int index) => keys[index];
        public int FindIn(int slot, IKeySlots peer) => peer.TryFind(KeyAt(slot).Value, out int index) ? index : -1;

        public bool TryFind(object? key, out int index)
        {
            index = -1;
            if (key is not ResultArray<int> indices || indices.Count != source.Rank || Count == 0) return false;
            int slot = 0;
            for (int i = 0; i < indices.Count; i++)
            {
                long offset = (long)indices[i] - source.GetLowerBound(i);
                int length = source.GetLength(i);
                if (offset < 0 || offset >= length) return false;
                slot = checked(slot * length + (int)offset);
            }
            index = slot;
            return true;
        }

        public KeySlotAlignment? TryAlign(IKeySlots after)
        {
            if (after is not Coordinates other || source.Rank != other.Source.Rank) return null;
            for (int i = 0; i < source.Rank; i++)
                if (source.GetLength(i) != other.Source.GetLength(i) ||
                    source.GetLowerBound(i) != other.Source.GetLowerBound(i)) return null;
            return new(Count, null, [], false);
        }
    }
}

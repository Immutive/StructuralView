namespace Immutive.StructuralView.Editing
{
    // A cursor describes a logical position. Only writes allocate tree nodes.
    internal sealed class Node
    {
        internal Dictionary<int, object?>? Values;
        internal Dictionary<int, Node>? Children;
        internal object? Sequence;
        internal bool Empty => Values is not { Count: > 0 } &&
            Children is not { Count: > 0 } && Sequence is null;
    }

    internal sealed class Cursor
    {
        private readonly Cursor? parent;
        private readonly int index;
        private readonly Action? check;
        private Node? root;
        private int nextId;

        internal Cursor() { }
        private Cursor(Cursor parent, int index, Action? check)
            => (this.parent, this.index, this.check) = (parent, index, check);

        internal Cursor Child(int index, Action? check = null) => new(this, index, check);
        internal int NewId() => parent is null ? checked(--nextId) : parent.NewId();

        internal Node? Find()
        {
            check?.Invoke();
            return parent is null ? root : parent.Find()?.Children?.GetValueOrDefault(index);
        }

        internal Node Ensure()
        {
            check?.Invoke();
            if (parent is null) return root ??= new();
            var children = parent.Ensure().Children ??= new();
            if (!children.TryGetValue(index, out var node)) children.Add(index, node = new());
            return node;
        }

        internal bool Changed => Find() is not null;

        internal void Revert()
        {
            check?.Invoke();
            if (parent is null) root = null;
            else if (parent.Find()?.Children?.Remove(index) == true) parent.Prune();
        }

        internal void Prune()
        {
            if (Find() is { Empty: true }) Revert();
        }
    }

    internal readonly record struct Slot<TOwner, T>(int Index);

    internal sealed class Field<T>(Cursor cursor, int index, T original)
    {
        internal T OriginalValue => original;
        internal T Value => cursor.Find()?.Values is { } map && map.TryGetValue(index, out var value)
            ? (T)value! : original;
        internal bool IsChanged => cursor.Find()?.Values?.ContainsKey(index) == true;

        internal void Set(T value)
        {
            if (Same(value, original)) Revert();
            else (cursor.Ensure().Values ??= new())[index] = value;
        }

        private static bool Same(T a, T b) => (a, b) switch
        {
            (decimal x, decimal y) => decimal.GetBits(x).SequenceEqual(decimal.GetBits(y)),
            (double x, double y) => BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y),
            (float x, float y) => BitConverter.SingleToInt32Bits(x) == BitConverter.SingleToInt32Bits(y),
            _ => EqualityComparer<T>.Default.Equals(a, b)
        };

        internal void Revert()
        {
            if (cursor.Find()?.Values?.Remove(index) == true) cursor.Prune();
        }
    }

    internal readonly record struct Scope<T>(T Original, Cursor Position)
    {
        internal Field<V> Field<V>(Slot<T, V> slot, V original)
            => new(Position, slot.Index, original);
        internal bool HasChanges => Position.Changed;
        internal void Revert() => Position.Revert();
    }

    internal sealed class Session<T, TFields>(T original, Func<Scope<T>, TFields> fields,
        Func<Scope<T>, T> build)
    {
        private readonly Cursor root = new();
        internal T Original => original;
        internal TFields Fields => fields(new(original, root));
        internal bool HasChanges => root.Changed;
        internal void Revert() => root.Revert();

        // Only the caller knows which exceptions express domain validation failures.
        internal bool TryBuild(out T candidate, out Exception? error, Func<Exception, bool>? expected = null)
        {
            try
            {
                candidate = HasChanges ? build(new(original, root)) : original;
                error = null;
                return true;
            }
            catch (Exception ex) when (expected?.Invoke(ex) == true)
            {
                candidate = default!;
                error = ex;
                return false;
            }
        }
    }
}

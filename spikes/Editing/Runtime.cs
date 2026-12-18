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

    public sealed class Cursor
    {
        private readonly Cursor? parent;
        private readonly int index;
        private readonly Action? check;
        private Node? root;
        private int nextId;

        public Cursor() { }
        private Cursor(Cursor parent, int index, Action? check)
            => (this.parent, this.index, this.check) = (parent, index, check);

        public Cursor Child(int index, Action? check = null) => new(this, index, check);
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

        public bool Changed => Find() is not null;

        public void Revert()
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

    public readonly record struct Slot<TOwner, T>(int Index);

    public sealed class Field<T>(Cursor cursor, int index, T original)
    {
        public T OriginalValue => original;
        public T Value => cursor.Find()?.Values is { } map && map.TryGetValue(index, out var value)
            ? (T)value! : original;
        public bool IsChanged => cursor.Find()?.Values?.ContainsKey(index) == true;

        public void Set(T value)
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

        public void Revert()
        {
            if (cursor.Find()?.Values?.Remove(index) == true) cursor.Prune();
        }
    }

    public readonly record struct Scope<T>(T Original, Cursor Position)
    {
        public Field<V> Field<V>(Slot<T, V> slot, V original)
            => new(Position, slot.Index, original);
        public bool HasChanges => Position.Changed;
        public void Revert() => Position.Revert();
    }

    public sealed class Session<T, TFields>(T original, Func<Scope<T>, TFields> fields,
        Func<Scope<T>, T> build)
    {
        private readonly Cursor root = new();
        public T Original => original;
        public TFields Fields => fields(new(original, root));
        public bool HasChanges => root.Changed;
        public void Revert() => root.Revert();

        // Only the caller knows which exceptions express domain validation failures.
        public bool TryBuild(out T candidate, out Exception? error, Func<Exception, bool>? expected = null)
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

namespace Immutive.StructuralView.Editing
{
    // Nonnegative identities refer to the original index. Added rows use session-unique negative IDs.
    // An order vector is allocated only on a structural edit, never on a scalar edit.
    public sealed class Rows<K, T, TFields>(Cursor cursor, IReadOnlyList<T> original,
        Func<T, K> key, Func<Scope<T>, TFields> fields, Func<Scope<T>, T> rebuild)
        where K : notnull
    {
        private sealed class Delta(int count)
        {
            internal readonly HashSet<int> Deleted = new();
            internal readonly List<int> Order = Enumerable.Range(0, count).ToList();
            internal readonly Dictionary<int, T> Added = new();
        }

        private Delta? State => (Delta?)cursor.Find()?.Sequence;
        private Delta Mutable()
        {
            var node = cursor.Ensure();
            return (Delta)(node.Sequence ??= new Delta(original.Count));
        }

        internal int Count => State?.Order.Count ?? original.Count;
        private int IdAt(int index) => State?.Order[index] ?? index;
        private T Read(int id) => id >= 0 ? original[id] : State!.Added[id];
        private void Check(int id)
        {
            if (id < 0 ? State?.Added.ContainsKey(id) != true :
                id >= original.Count || State?.Deleted.Contains(id) == true)
                throw new InvalidOperationException("Removed row");
        }

        private bool searched;
        private Dictionary<K, int>? indexByKey;

        private int? Lookup(K value)
        {
            ArgumentNullException.ThrowIfNull(value);
            int? match = null;
            // Removed original keys remain reserved until commit.
            if (searched && original.Count >= 256)
            {
                // Index immutable originals on repeated lookup. Added/deleted rows stay in the delta.
                if (indexByKey is null)
                {
                    var map = new Dictionary<K, int>(original.Count);
                    for (int i = 0; i < original.Count; i++)
                    {
                        K k = key(original[i]);
                        if (!map.TryAdd(k, i)) map[k] = -1;
                    }
                    indexByKey = map;
                }
                if (indexByKey.TryGetValue(value, out int found))
                    match = found >= 0 ? found : throw new InvalidOperationException("Duplicate row key");
            }
            else
            {
                for (var i = 0; i < original.Count; i++) Match(i, original[i]);
                searched = true;
            }
            if (State is { } state)
                foreach (var row in state.Added) Match(row.Key, row.Value);
            return match;

            void Match(int id, T row)
            {
                if (!EqualityComparer<K>.Default.Equals(key(row), value)) return;
                if (match.HasValue) throw new InvalidOperationException("Duplicate row key");
                match = id;
            }
        }

        private int Require(K value)
        {
            int id = Lookup(value) ?? throw new KeyNotFoundException();
            Check(id);
            return id;
        }

        internal int Removed => State?.Deleted.Count ?? 0;
        internal bool Changed => cursor.Changed;
        internal T PreviewAt(int index)
        {
            int id = IdAt(index);
            var item = Read(id);
            return cursor.Find()?.Children?.ContainsKey(id) == true
                ? rebuild(new(item, cursor.Child(id))) : item;
        }
        internal int Locate(int token) => State?.Order.IndexOf(token)
            ?? ((uint)token < (uint)original.Count ? token : -1);
        internal int TokenAt(int index) => IdAt(index);
        internal TFields At(int index)
        {
            int id = IdAt(index);
            return fields(new(Read(id), cursor.Child(id, () => Check(id))));
        }

        public TFields ByKey(K value)
        {
            int id = Require(value);
            return fields(new(Read(id), cursor.Child(id, () => Check(id))));
        }

        public void Add(T row)
        {
            if (Lookup(key(row)).HasValue) throw new InvalidOperationException("Reserved row key");
            var id = cursor.NewId();
            var state = Mutable();
            state.Added.Add(id, row);
            state.Order.Add(id);
        }

        public void Remove(K value)
        {
            int id = Require(value);
            cursor.Child(id).Revert();
            var state = Mutable();
            state.Order.Remove(id);
            if (id >= 0) state.Deleted.Add(id);
            else state.Added.Remove(id);
            Normalize(state);
        }

        public void Move(K value, int index)
        {
            int id = Require(value);
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (IdAt(index) == id) return;
            var state = Mutable();
            state.Order.Remove(id);
            state.Order.Insert(index, id);
            Normalize(state);
        }

        public void Revert(K value)
        {
            int id = Lookup(value) ?? throw new KeyNotFoundException();
            if (id < 0) { Remove(value); return; }
            cursor.Child(id).Revert();
            if (State is not { } state) return;
            state.Order.Remove(id);
            state.Deleted.Remove(id);
            state.Order.Insert(Math.Min(id, state.Order.Count), id);
            Normalize(state);
        }

        private void Normalize(Delta state)
        {
            if (state.Added.Count != 0 || !state.Order.SequenceEqual(Enumerable.Range(0, original.Count))) return;
            cursor.Ensure().Sequence = null;
            cursor.Prune();
        }

        public void RevertAll() => cursor.Revert();

        public T[] Build()
        {
            var result = new T[Count];
            var seen = new HashSet<K>(result.Length);
            var changed = cursor.Find()?.Children;
            for (int i = 0; i < result.Length; i++)
            {
                int id = IdAt(i);
                T item = Read(id);
                T next = changed?.ContainsKey(id) == true
                    ? rebuild(new(item, cursor.Child(id))) : item;
                if (key(next) is not { } k || !EqualityComparer<K>.Default.Equals(k, key(item)) || !seen.Add(k))
                    throw new InvalidOperationException("Invalid, changed or duplicate key");
                result[i] = next;
            }
            return result;
        }
    }
}

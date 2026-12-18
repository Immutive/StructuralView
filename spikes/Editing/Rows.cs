namespace Immutive.StructuralView.Editing
{
    // Nonnegative identities refer to the original index. Added rows use session-unique negative IDs.
    // An order vector is allocated only on a structural edit, never on a scalar edit.
    internal sealed class Rows<K, T, TFields>(Cursor cursor, IReadOnlyList<T> original,
        Func<T, K> key, Func<Scope<T>, TFields> fields, Func<Scope<T>, T> rebuild)
        where K : notnull
    {
        private sealed class Delta(int count)
        {
            internal readonly List<int> Order = Enumerable.Range(0, count).ToList();
            internal readonly Dictionary<int, T> Added = new();
        }

        private Delta? State => (Delta?)cursor.Find()?.Sequence;
        private Delta Mutable()
        {
            var node = cursor.Ensure();
            return (Delta)(node.Sequence ??= new Delta(original.Count));
        }

        private int Count => State?.Order.Count ?? original.Count;
        private int IdAt(int index) => State?.Order[index] ?? index;
        private T Read(int id) => id >= 0 ? original[id] : State!.Added[id];
        private void Check(int id)
        {
            if (!(State?.Order.Contains(id) ?? (id >= 0 && id < original.Count)))
                throw new InvalidOperationException("Removed row");
        }

        private int? Lookup(K value)
        {
            ArgumentNullException.ThrowIfNull(value);
            int? match = null;
            // Removed original keys remain reserved until commit.
            for (var i = 0; i < original.Count; i++) Match(i, original[i]);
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

        internal TFields ByKey(K value)
        {
            int id = Require(value);
            return fields(new(Read(id), cursor.Child(id, () => Check(id))));
        }

        internal void Add(T row)
        {
            if (Lookup(key(row)).HasValue) throw new InvalidOperationException("Reserved row key");
            var id = cursor.NewId();
            var state = Mutable();
            state.Added.Add(id, row);
            state.Order.Add(id);
        }

        internal void Remove(K value)
        {
            int id = Require(value);
            cursor.Child(id).Revert();
            var state = Mutable();
            state.Order.Remove(id);
            state.Added.Remove(id);
            Normalize(state);
        }

        internal void Move(K value, int index)
        {
            int id = Require(value);
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (IdAt(index) == id) return;
            var state = Mutable();
            state.Order.Remove(id);
            state.Order.Insert(index, id);
            Normalize(state);
        }

        internal void Revert(K value)
        {
            int id = Lookup(value) ?? throw new KeyNotFoundException();
            if (id < 0) { Remove(value); return; }
            cursor.Child(id).Revert();
            if (State is not { } state) return;
            state.Order.Remove(id);
            state.Order.Insert(Math.Min(id, state.Order.Count), id);
            Normalize(state);
        }

        private void Normalize(Delta state)
        {
            if (state.Added.Count != 0 || !state.Order.SequenceEqual(Enumerable.Range(0, original.Count))) return;
            cursor.Ensure().Sequence = null;
            cursor.Prune();
        }

        internal void RevertAll() => cursor.Revert();

        internal T[] Build()
        {
            var result = new T[Count];
            var seen = new HashSet<K>();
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

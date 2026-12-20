namespace Immutive.StructuralView.Editing
{
    // Nonnegative identities refer to the original index. Added rows use session-unique negative IDs.
    // An order vector is allocated only on a structural edit, never on a scalar edit.
    /// <summary>A keyed collection in one draft. Keys identify rows across moves.</summary>
    public sealed class EditRows<K, T, TFields> where K : notnull
    {
        private readonly Cursor cursor;
        internal (Draft, string) Source => (cursor.Draft, cursor.Address(0));
        private readonly IReadOnlyList<T> original;
        private readonly Func<T,K> key;
        private readonly Func<EditScope<T>, TFields> fields;
        private readonly Func<EditScope<T>, T> rebuild;
        internal EditRows(Cursor cursor, IReadOnlyList<T> original, Func<T,K> key,
            Func<EditScope<T>, TFields> fields, Func<EditScope<T>, T> rebuild)
            => (this.cursor, this.original, this.key, this.fields, this.rebuild) =
                (cursor, original, key, fields, rebuild);

        private sealed class Delta(int count) : ISequence
        {
            public ISequence Copy()
            {
                var result = new Delta(0);
                result.Deleted.UnionWith(Deleted);
                result.Order.AddRange(Order);
                foreach (var item in Added) result.Added.Add(item.Key, item.Value);
                return result;
            }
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

    /// <summary>Capture the current storage order before applying view-specific LINQ operations.</summary>
    public IReadOnlyList<K> Keys()
    {
        var result = new K[Count];
        for (var i = 0; i < result.Length; i++) result[i] = key(Read(IdAt(i)));
        return result;
    }

        internal IEnumerable<(K Key, TFields Fields)> ViewRows()
        {
            var seen = new HashSet<K>(Count);
            for (int i = 0; i < Count; i++)
            {
                int id = IdAt(i);
                var item = Read(id);
                var value = key(item);
                ArgumentNullException.ThrowIfNull(value);
                if (!seen.Add(value)) throw new InvalidOperationException("Duplicate row key");
                yield return (value, BindRow(id, item));
            }
        }

        private TFields BindRow(int id, T item) => fields(new(item, cursor.Child(id, () => Check(id))));

        /// <summary>Visit only rows with draft values or invalid text. Structural changes are reported separately.</summary>
        public IEnumerable<(K Key, TFields Fields)> PendingRows()
        {
            var changed = cursor.Find()?.Children;
            if (changed == null || changed.Count == 0) yield break;
            IEnumerable<int> ids = State is { } state ? state.Order.Where(changed.ContainsKey) : changed.Keys.Order();
            foreach (int id in ids)
            {
                var item = Read(id);
                yield return (key(item), BindRow(id, item));
            }
        }

        // Only immutable original rows without a draft can reuse a clean result.
        // 元の行番号は移動後も一定。追加行、入力エラー、変更のある枝は毎回評価する。
        internal IEnumerable<(int Id, K Key, TFields Fields, bool Original)> ValidationRows(HashSet<int>? clean)
        {
            var node = cursor.Find();
            var order = (node?.Sequence as Delta)?.Order;
            if (clean?.Count == original.Count && order == null)
            {
                foreach (var (value, row) in PendingRows())
                    yield return (0, value, row, false);
                yield break;
            }
            for (int i = 0; i < (order?.Count ?? original.Count); i++)
            {
                int id = order?[i] ?? i;
                bool unchanged = id >= 0 && node?.Children?.ContainsKey(id) != true;
                if (unchanged && clean?.Contains(id) == true) continue;
                var item = Read(id);
                yield return (id, key(item), BindRow(id, item), unchanged);
            }
        }

        /// <summary>Describe added, removed or moved rows relative to the original sequence.</summary>
        public IReadOnlyList<RowChange<K>> Changes()
        {
            if (State is not { } state) return [];
            var changes = new List<RowChange<K>>();
            foreach (var id in state.Deleted.Order())
                changes.Add(new(key(original[id]), RowOperation.Removed, id, null));
            // Compare survivors in their relative order. An insertion alone does not move every later row.
            int survivor = 0;
            for (int i = 0; i < state.Order.Count; i++)
            {
                int id = state.Order[i];
                if (id < 0) changes.Add(new(key(Read(id)), RowOperation.Added, null, i));
                else
                {
                    while (state.Deleted.Contains(survivor)) survivor++;
                    if (id != survivor++) changes.Add(new(key(original[id]), RowOperation.Moved, id, i));
                }
            }
            return changes;
        }

        /// <summary>Row count including additions and excluding removals.</summary>
        public int Count => State?.Order.Count ?? original.Count;
        private int IdAt(int index) => State?.Order[index] ?? index;
        private T Read(int id) => id >= 0 ? original[id] : State!.Added[id];
        private void Check(int id)
        {
            if (id < 0 ? State?.Added.ContainsKey(id) != true :
                id >= original.Count || State?.Deleted.Contains(id) == true)
                throw new StaleEditException("Removed row");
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

        /// <summary>Whether the collection or its rows contain draft changes.</summary>
        public bool HasChanges => cursor.Find()?.Changed == true;
        /// <summary>Find the active row by its key, independent of display order.</summary>
        public TFields ByKey(K value)
        {
            int id = Require(value);
            return BindRow(id, Read(id));
        }

        /// <summary>Append a row with an unused key.</summary>
        public void Add(T row)
        {
            cursor.Draft.Check(true);
            if (Lookup(key(row)).HasValue) throw new InvalidOperationException("Reserved row key");
            var id = cursor.NewId();
            var state = Mutable();
            state.Added.Add(id, row);
            state.Order.Add(id);
            cursor.Draft.Publish();
        }

        /// <summary>Remove the active row with this key.</summary>
        public void Remove(K value)
        {
            cursor.Draft.Check(true);
            int id = Require(value);
            cursor.Child(id).Revert();
            var state = Mutable();
            state.Order.Remove(id);
            if (id >= 0) state.Deleted.Add(id);
            else state.Added.Remove(id);
            Normalize(state);
            cursor.Draft.Publish();
        }

        /// <summary>Move a row to the specified zero-based storage position.</summary>
        public void Move(K value, int index)
        {
            cursor.Draft.Check(true);
            int id = Require(value);
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (IdAt(index) == id) return;
            var state = Mutable();
            state.Order.Remove(id);
            state.Order.Insert(index, id);
            Normalize(state);
            cursor.Draft.Publish();
        }

        /// <summary>Reset a row to its original state and position, or remove a draft addition.</summary>
        public void Revert(K value)
        {
            cursor.Draft.Check(true);
            int id = Lookup(value) ?? throw new KeyNotFoundException();
            if (id < 0) { Remove(value); return; }
            bool changed = cursor.Child(id).Revert();
            if (State is not { } state || state.Order.IndexOf(id) == id)
            {
                if (changed) cursor.Draft.Publish();
                return;
            }
            state.Order.Remove(id);
            state.Deleted.Remove(id);
            state.Order.Insert(Math.Min(id, state.Order.Count), id);
            Normalize(state);
            cursor.Draft.Publish();
        }

        private void Normalize(Delta state)
        {
            if (state.Added.Count != 0 || !state.Order.SequenceEqual(Enumerable.Range(0, original.Count))) return;
            cursor.Ensure().Sequence = null;
            cursor.Prune();
        }

        /// <summary>Discard all changes to this collection.</summary>
        public void RevertAll()
        {
            if (cursor.Revert()) cursor.Draft.Publish();
        }

        /// <summary>Rebuild the current sequence in storage order for the generated editor.</summary>
        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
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

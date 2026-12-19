namespace GeneratedSample
{
    using OrderExample;
    using Immutive.StructuralView.Editing;

    internal sealed class ExactAmount : IEqualityComparer<decimal>
    {
        public bool Equals(decimal x, decimal y) => decimal.GetBits(x).SequenceEqual(decimal.GetBits(y));
        public int GetHashCode(decimal value) => value.GetHashCode();
    }

    public static class Probe
    {
        private static void Verify(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name);
        }

        public static void Run()
        {
            var range = Interval.StructureSchema.BeginEdit(new Interval(10, 20));
            range.Fields.Start.Set(30);
            Throws<ArgumentOutOfRangeException>(() => range.TryBuild(out _, out _));
            Verify(!range.TryBuild(out _, out var error, e => e is ArgumentOutOfRangeException) &&
                error is ArgumentOutOfRangeException && range.Fields.Start.Value == 30, "invalid draft");
            range.Fields.End.Set(40);
            Verify(range.TryBuild(out var valid, out _) && valid.Start == 30 && valid.End == 40 &&
                range.Original.Start == 10, "recover");

            var hidden = Hidden.StructureSchema.BeginEdit(new Hidden("private", 1m));
            hidden.Fields.Amount.Set(1.00m);
            Verify(!hidden.HasChanges && hidden.TryBuild(out var same, out _) &&
                ReferenceEquals(same, hidden.Original), "equivalent amount");
            hidden.Fields.Amount.Set(2.00m);
            Verify(hidden.HasChanges && hidden.TryBuild(out var saved, out _) && saved.Keeps("private") &&
                decimal.GetBits(saved.Amount).SequenceEqual(decimal.GetBits(2.00m)), "factory and scale");

            // A manually bound editor and the corresponding schema share the same policy.
            var exact = new ExactAmount();
            var schema = Hidden.StructureSchema;
            var precise = schema.WithComparer(schema.GetField<decimal>("Amount"), exact, "decimal-bits");
            var amount = new Field<decimal>(new Cursor(), 0, hidden.Original.Amount, exact);
            amount.Set(1.00m);
            var preciseValue = Hidden.Update(hidden.Original, amount.Value);
            Verify(amount.IsChanged && !schema.Compare(hidden.Original, preciseValue).HasChanges &&
                precise.Compare(hidden.Original, preciseValue).HasChanges, "explicit precision");

            var address = new Address("Kyoto");
            var locations = Locations.StructureSchema.BeginEdit(new Locations(address, address));
            locations.Fields.Shipping.City.Set("Nara");
            Verify(locations.TryBuild(out var moved, out _) && moved.Shipping.City == "Nara" &&
                ReferenceEquals(address, moved.Billing), "same type and shared reference");

            var before = OrderCase.Before();
            var session = Order.StructureSchema.BeginEdit(before);
            var rows = session.Fields.Lines;
            var line = rows.ByKey(7);
            Verify(!session.HasChanges && line.Quantity.Value == 1, "lazy read");
            Throws<KeyNotFoundException>(() => rows.ByKey(99));
            Throws<InvalidOperationException>(() => rows.Add(before.Lines[0]));
            Throws<ArgumentOutOfRangeException>(() => rows.Move(7, 2));
            Verify(!session.HasChanges, "failed commands");
            rows.Move(7, 1);
            line.UnitPrice.Set(200m);
            rows.ByKey(7).Quantity.Set(3);
            session.Fields.Shipping.Cost.Set(5m);
            Verify(session.TryBuild(out var next, out _) && next.Lines[1].Subtotal == 600m &&
                next.Lines[1].Id == 7 && next.Shipping.Cost == 5m && before.Lines[0].Subtotal == 100m &&
                ReferenceEquals(before.Lines[1], next.Lines[0]) &&
                Order.StructureSchema.Compare(before, next).HasChanges, "move and build");
            rows.Revert(7);
            Verify(line.Quantity.Value == 1 && session.HasChanges &&
                session.TryBuild(out next, out _) && ReferenceEquals(next.Lines, before.Lines), "row revert");
            session.Fields.Shipping.Revert();
            Verify(!session.HasChanges, "pruned");

            rows.Remove(7);
            Throws<InvalidOperationException>(() => line.UnitPrice.Set(3m));
            Verify(session.TryBuild(out next, out _) && next.Lines.Single().Id == 8, "delete");
            rows.Revert(7);
            rows.Add(new Line(9, 10, 2));
            var old = rows.ByKey(9);
            old.Quantity.Set(4);
            Verify(session.TryBuild(out next, out _) && next.Lines[2].Subtotal == 40m, "insert");
            rows.Remove(9);
            Verify(!session.HasChanges, "insert then remove");
            rows.Add(new Line(9, 2, 1));
            Throws<InvalidOperationException>(() => old.Quantity.Set(20));
            rows.RevertAll();
            Verify(!session.HasChanges, "revert all rows");
            var duplicate = Order.StructureSchema.BeginEdit(new Order(before.Shipping, [before.Lines[0], before.Lines[0]]));
            Throws<InvalidOperationException>(() => duplicate.Fields.Lines.ByKey(7));

            // Compare a deterministic stream of commands with a plain mutable reference list.
            var random = new Random(171);
            var expected = before.Lines.ToList();
            int newKey = 20;
            for (int step = 0; step < 300; step++)
            {
                int i = random.Next(expected.Count);
                switch (random.Next(5))
                {
                    case 0:
                        var added = new Line(newKey++, 2, 3);
                        rows.Add(added);
                        expected.Add(added);
                        break;
                    case 1 when expected.Count > 1:
                        rows.Remove(expected[i].Id);
                        expected.RemoveAt(i);
                        break;
                    case 2:
                        int target = random.Next(expected.Count);
                        var row = expected[i];
                        rows.Move(row.Id, target);
                        expected.RemoveAt(i);
                        expected.Insert(target, row);
                        break;
                    case 3:
                        session.Revert();
                        expected = before.Lines.ToList();
                        break;
                    default:
                        rows.ByKey(expected[i].Id).Quantity.Set(step);
                        expected[i] = expected[i] with { Quantity = step };
                        break;
                }
                Verify(session.TryBuild(out next, out _) && next.Lines.SequenceEqual(expected) &&
                    session.HasChanges == !expected.SequenceEqual(before.Lines), "command " + step);
            }

            // Force the second-lookup index. A duplicate must not silently select either occurrence.
            // 2 回目の検索で索引を構築する。重複キーの一方を誤更新しないことを確認する。
            var many = Enumerable.Range(0, 300).Select(i => new Line(i, 1m, 1)).ToArray();
            var large = Order.StructureSchema.BeginEdit(new Order(before.Shipping, [.. many, many[299]]));
            var indexed = large.Fields.Lines;
            _ = indexed.ByKey(0);
            Throws<InvalidOperationException>(() => indexed.ByKey(299));
            Throws<KeyNotFoundException>(() => indexed.ByKey(700));
            Verify(!large.HasChanges, "indexed rejection");
            indexed.Add(new Line(700, 2m, 3));
            indexed.ByKey(700).Quantity.Set(4);
            Verify(indexed.ByKey(700).Quantity.Value == 4, "addition after indexing");
            indexed.Remove(700);
            Verify(!large.HasChanges, "indexed removal");

            var basket = new Basket([.. before.Lines]);
            var edit = Basket.StructureSchema.BeginEdit(basket);
            var items = edit.Fields.Items;
            items.ByKey(7).Quantity.Set(5);
            items.Add(new Line(10, 3, 1));
            items.Move(10, 0);
            items.Remove(8);
            Verify(edit.TryBuild(out var updated, out _) && updated.Items.Length == 2 &&
                updated.Items[0].Id == 10 && updated.Items[1].Quantity == 5 && basket.Items[0].Quantity == 1,
                "immutable array");
            edit.Revert();
            Verify(!edit.HasChanges && edit.TryBuild(out updated, out _) && ReferenceEquals(basket, updated), "identity");
        }
    }
}

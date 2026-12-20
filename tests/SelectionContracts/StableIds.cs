using Immutive.StructuralView;
using OrderExample;

[GenerateStructureSchema("shipping")]
internal sealed partial record ShippingEstimate(Delivery Delivery);

[GenerateStructureSchema("shipping")]
internal sealed partial record ShippingInvoice(Charges Charges);

internal sealed record Delivery(decimal Fee);
internal sealed record Charges(decimal ShippingFee);

internal static class StableIds
{
    internal static void Check()
    {
        MoveFee();
        CheckNamespaces();
        CheckRepeated();
        CheckGeneratedRepeat();
        CheckRules();
        CheckSequenceRules();
        RejectAmbiguity();
        UseCase.Verified(12);
        UseCase.Verified(26);
    }

    private static void MoveFee()
    {
        var before = ShippingEstimate.StructureSchema.WithFieldId(ShippingEstimate.StructureFields.Delivery.Fee, "delivery-fee");
        var after = ShippingInvoice.StructureSchema.WithFieldId(ShippingInvoice.StructureFields.Charges.ShippingFee, "delivery-fee");
        var saved = before.Select(ShippingEstimate.StructureFields.Delivery.Fee).SaveSelection();
        var reference = before.GetDescendants().Single(f => f.Id == "delivery-fee").Reference;
        if (reference != new StructureFieldReference(before.Id, "delivery-fee")
            || !after.TryGetField(reference, out var moved) || moved.MemberId != nameof(Charges.ShippingFee)
            || moved.Reference != reference
            || after.TryGetField(new StructureFieldReference("other", reference.FieldId), out _)
            || after.TryGetField(default(StructureFieldReference), out _))
            throw new InvalidOperationException("移動後の項目をスキーマ ID と項目 ID の組で識別できません。");
        Reject<ArgumentException>(() => new StructureFieldReference("", reference.FieldId));
        Reject<ArgumentException>(() => new StructureFieldReference(reference.SchemaId, "  "));
        var previous = StructureDefinitionSnapshot.FromJson(before.ExportStructure(t => t.Name).ToJson());
        var current = StructureDefinitionSnapshot.FromJson(after.ExportStructure(t => t.Name).ToJson());
        var move = previous.Compare(current).Single(change => change.FieldId == "delivery-fee");
        if (move is not { Kind: StructureDefinitionChangeKind.Modified,
            Before.ParentId: "auto:m:Delivery", After.ParentId: "auto:m:Charges" })
            throw new InvalidOperationException("送料の移動を 1 件の変更として検出できません。");

        var reflected = StructureSchema.From<ShippingInvoice>("shipping");
        var charges = StructureSchema.Define<Charges>("charges", b => b.Scalar("ShippingFee", x => x.ShippingFee));
        var manual = StructureSchema.Define<ShippingInvoice>("shipping", b => b.Group("Charges", x => x.Charges, charges));
        foreach (var schema in new[] { after,
            reflected.WithFieldId(reflected.GetField<decimal>("Charges", "ShippingFee"), "delivery-fee"),
            manual.WithFieldId(manual.GetField<decimal>("Charges", "ShippingFee"), "delivery-fee") })
        {
            var selected = schema.RestoreSelection(saved);
            var value = selected.Read(new(new(900m))).Values.Single();
            if (value.Value is not 900m || value.Path is not [{ MemberId: "Charges" }, { MemberId: "ShippingFee" }]
                || !schema.TryGetField("shipping", "delivery-fee", out var fee)
                || schema.GetParent(fee)?.MemberId != "Charges" || selected.SaveSelection() != saved
                || current.Compare(schema.ExportStructure(t => t.Name)).Count != 0
                || schema.TryGetField("shipping", "auto:m:Charges/m:ShippingFee", out _))
                throw new InvalidOperationException("送料の固定 ID か移動後の読み取り位置が不正です。");
        }

        // 過去の自動 ID そのものを指定して、発行済みの選択も移行できる。
        // Use the previous automatic ID as the stable ID to migrate existing selections.
        var automatic = ShippingEstimate.StructureSchema.Select(ShippingEstimate.StructureFields.Delivery.Fee).SaveSelection();
        var migrated = ShippingInvoice.StructureSchema.WithFieldId(ShippingInvoice.StructureFields.Charges.ShippingFee,
            "auto:m:Delivery/m:Fee");
        if (migrated.RestoreSelection(automatic).Read(new(new(50m))).Values.Single().Value is not 50m)
            throw new InvalidOperationException("旧経路の ID を指定して移行できません。");
        Reject<StructureSelectionRestoreException>(() => after.RestoreSelection(automatic));
    }

    private static void CheckNamespaces()
    {
        // 両方の親と別のスキーマの同名 ID を残したまま、一つの項目だけを移動する。
        // Move one field while retaining both parents and the same ID in a separate schema.
        static StructureSchema<Pair> Make(bool left)
        {
            static StructureSchema<Label> Side(bool include)
            {
                var side = StructureSchema.Define<Label>("label", b =>
                {
                    b.Scalar("Code", x => x.Code);
                    if (include) b.Scalar("Name", x => x.Name);
                });
                return include ? side.WithFieldId(side.GetField<string>("Name"), "name") : side;
            }
            var pair = StructureSchema.Define<Pair>("pair", b =>
            {
                b.Group("Left", x => x.Left, Side(left));
                b.Group("Right", x => x.Right, Side(!left));
            });
            var extra = StructureSchema.Define<Label>("summary", b => b.Scalar("Summary", x => x.Name));
            return pair.Extend(extra.WithFieldId(extra.GetField<string>("Summary"), "name"), x => x.Left, out _);
        }

        var original = Make(true);
        var revised = Make(false);
        var move = original.ExportStructure(t => t.Name).Compare(revised.ExportStructure(t => t.Name)).Single();
        var saved = original.Select(original.GetField<string>("Left", "Name"),
            original.GetField<string>("Summary")).SaveSelection();
        if (move is not { SchemaId: "pair", FieldId: "name", Before.ParentId: "auto:m:Left", After.ParentId: "auto:m:Right" }
            || !revised.RestoreSelection(saved).Read(new(new("a", "1"), new("b", "2"))).Values
                .Select(value => value.Value).SequenceEqual(["b", "a"]))
            throw new InvalidOperationException("別のスキーマにある同名の ID と移動した項目を混同しました。");
    }

    private sealed record Line(int Id, Charges Charges);
    private sealed record Shipment(IReadOnlyList<Line> Lines);

    private static void CheckRepeated()
    {
        var input = new Shipment([new(8, new(120m)), new(7, new(150m))]);
        var line = StructureSchema.Define<Line>("line", b => b.Scalar("Fee", x => x.Charges.ShippingFee));
        var original = StructureSchema.Define<Shipment>("shipments", b =>
            b.Repeat("Lines", x => x.Lines, x => x.Id, line, policyId: "id/v1"));
        var lines = original.GetRepeat<Line>("Lines");
        var fee = line.GetField<decimal>("Fee");
        var choose = lines.ByKey(7).Get(fee);
        var filter = lines.Where(fee, x => x > 125m).Get(fee);
        var pinned = original.WithFieldId(lines, "items").WithFieldId(lines.All().Get(fee), "fee/円");
        var saved = pinned.Select(choose).SaveSelection();
        if (pinned.Select(filter).Read(input).Values.Single().Value is not 150m)
            throw new InvalidOperationException("固定前に組み立てた条件で選択できません。");

        var charges = StructureSchema.Define<Charges>("charges", b => b.Scalar("Amount", x => x.ShippingFee));
        charges = charges.WithFieldId(charges.GetField<decimal>("Amount"), "fee/円");
        var revised = StructureSchema.Define<Line>("line", b => b.Group("Charges", x => x.Charges, charges));
        StructureSchema<Shipment> Build(string scope, string policy)
        {
            var schema = StructureSchema.Define<Shipment>("shipments", b =>
                b.Repeat("Items", x => x.Lines, x => x.Id, revised, policyId: policy));
            return schema.WithFieldId(schema.GetRepeat<Line>("Items"), scope);
        }
        var current = Build("items", "id/v1").RestoreSelection(saved);
        if (current.SaveSelection() != saved || current.Read(input).Values.Single() is not
            { Value: 150m, Path: [{ MemberId: "Items" }, { Key: 7 }, { MemberId: "Charges" }, { MemberId: "Amount" }] })
            throw new InvalidOperationException("繰り返しの中を移動した項目の保存と復元が一致しません。");
        Reject<StructureSelectionRestoreException>(() => Build("items", "id/v2").RestoreSelection(saved));
        Reject<StructureSelectionRestoreException>(() => Build("others", "id/v1").RestoreSelection(saved));
        var widened = StructureSchema.Define<Shipment>("shipments", b =>
            b.Repeat("Items", x => x.Lines, x => (long)x.Id, revised, policyId: "id/v1"));
        Reject<StructureSelectionRestoreException>(() =>
            widened.WithFieldId(widened.GetRepeat<Line>("Items"), "items").RestoreSelection(saved));
        Reject<ArgumentException>(() => original.WithFieldId(choose, "individual"));
        Reject<ArgumentException>(() => original.WithFieldId(filter, "conditional"));
    }

    private static void CheckGeneratedRepeat()
    {
        var lines = StoredOrder.StructureFields.Lines;
        var generated = StoredOrder.StructureSchema.WithFieldId(lines.Source, "details")
            .WithFieldId(lines.All().UnitPrice, "net-price");
        var saved = generated.Select(lines.ByKey(7).UnitPrice).SaveSelection();
        var reflected = StructureSchema.From<StoredOrder>("orders");
        var items = reflected.GetRepeat<StoredLine>("Lines");
        var price = items.Element.GetField<decimal>("price");
        var changed = reflected.WithFieldId(items, "details").WithFieldId(items.All().Get(price), "net-price");
        var selected = changed.Select(changed.GetRepeat<StoredLine>("Lines").ByKey(7).Get(price));
        if (selected.SaveSelection() != saved ||
            changed.RestoreSelection(saved).Read(new([new(7, 100m, 0m)])).Values.Single().Value is not 100m)
            throw new InvalidOperationException("明細の固定 ID が生成と Reflection で一致しません。");
    }

    private sealed record Label(string Name, string Code);
    private sealed record Package(Label Label);

    private static void CheckRules()
    {
        var label = StructureSchema.Define<Label>("label", b =>
        {
            b.Scalar("Name", x => x.Name);
            b.Scalar("Code", x => x.Code);
        });
        var name = label.GetField<string>("Name");
        var configured = label.WithContract(name, new(meaningId: "customer"))
            .WithComparer(name, StringComparer.OrdinalIgnoreCase, "case/v1")
            .WithFormat(name, (value, _) => value.ToUpperInvariant())
            .WithFieldId(name, "recipient");
        var schema = StructureSchema.Define<Package>("packages", b => b.Group("Label", x => x.Label, configured));
        var group = schema.GetGroup<Label>("Label");
        var changed = schema.WithFieldId(group, "address")
            .Transform(group, local => local.Extend(b => b.Scalar("Length", x => x.Name.Length)));
        var selected = changed.Select(group.Get(name));
        var saved = selected.SaveSelection();
        var a = new Package(new("abc", "1"));
        var b = new Package(new("Abc", "1"));
        var previous = StructureDefinitionSnapshot.FromJson(changed.ExportStructure(t => t.Name).ToJson());
        if (selected.Compare(a, b).HasChanges || selected.Read(a).ForDisplay(new()).Values.Single().Text != "ABC"
            || changed.RestoreSelection(saved).Read(a).Values.Single().Value is not "abc" || !changed.TryGetField("packages", "recipient", out var field)
            || field.Contract is not { MeaningId: "customer", ComparisonId: "case/v1" }
            || changed.GetParent(field)?.Id != "address" || name.Id != "auto:m:Name"
            || previous.Compare(changed.ExportStructure(t => t.Name)).Count != 0)
            throw new InvalidOperationException("元のハンドル、契約、比較、表示規則のいずれかが変わりました。");
        Reject<InvalidOperationException>(() => selected.WithFieldId(group, "address"));
    }

    private sealed record Product(int Id, string Code);
    private sealed record Stock(Product[][] Batches);

    private static void CheckSequenceRules()
    {
        var declaration = StructureSchema.Define<Product>("product", b =>
        {
            b.Scalar("Id", x => x.Id);
            b.Scalar("Code", x => x.Code);
        });
        var code = declaration.GetField<string>("Code");
        var product = declaration.WithContract(code, new(meaningId: "product-code"))
            .WithComparer(code, StringComparer.OrdinalIgnoreCase, "fold")
            .WithFormat(code, (value, _) => value.ToUpperInvariant())
            .WithFieldId(code, "sku");
        var products = StructureSchema.Sequence<Product[], Product>("products", product, out var items);
        var keyed = StructureSchema.Sequence<Product[], Product, int>("by-id", x => x.Id, product, out var byId);
        var batches = StructureSchema.Sequence<Product[][], Product[]>("batches", keyed, out var groups);
        var stock = StructureSchema.Define<Stock>("stock", b => b.Repeat("Batches", x => x.Batches, products));
        var lists = stock.GetRepeat<Product[]>("Batches");
        Product a = new(7, "a"), equivalent = new(7, "A"), changed = new(7, "B");
        Verify(product, code, a, equivalent, changed);
        Verify(products, items.ByIndex(0).Get(code), [a], [equivalent], [changed]);
        Verify(keyed, byId.ByKey(7).Get(code), [a], [equivalent], [changed]);
        Verify(batches, groups.ByIndex(0).Repeat(byId).ByKey(7).Get(code), [[a]], [[equivalent]], [[changed]]);
        Verify(stock, lists.ByIndex(0).Repeat(items).ByIndex(0).Get(code), new([[a]]), new([[equivalent]]), new([[changed]]));
        if (!ReferenceEquals(items.Element, products.GetRepeat<Product>().Element) ||
            !ReferenceEquals(byId.Element, batches.GetRepeat<Product[]>().Element.GetRepeat<Product>().Element))
            throw new InvalidOperationException("一覧の再取得で要素の定義が変わりました。");

        var renamed = batches.WithFieldId(groups.All().Repeat(byId).All().Get(code), "article");
        Verify(renamed, groups.ByIndex(0).Repeat(byId).ByKey(7).Get(code), [[a]], [[equivalent]], [[changed]], "article");
        var filtered = groups.All().Repeat(byId).Where(code, value => value == "a").Get(code);
        if (renamed.Select(filtered).Read([[a], [equivalent]]).Values.Single().Value is not "a")
            throw new InvalidOperationException("固定 ID を変える前の条件で一覧を選択できません。");
        if (renamed.TryGetField(renamed.Id, "sku", out _) || !batches.TryGetField(batches.Id, "sku", out _))
            throw new InvalidOperationException("一覧に配置した項目の固定 ID を独立に変更できません。");
        Reject<ArgumentException>(() => products.WithFieldId(items.ByIndex(0).Get(code), "individual"));
        Reject<ArgumentException>(() => products.WithFieldId(items.All().Get(code), "auto:e/m:Id"));

        // 配置する段で初めて兄弟の自動 ID と衝突する。
        // The collision with a sibling's automatic ID appears only after placement.
        Reject<ArgumentException>(() => StructureSchema.Sequence<Product[], Product>("products",
            declaration.WithFieldId(code, "auto:e/m:Id"), out _));
        var inner = StructureSchema.Sequence<Product[], Product, int>("products", x => x.Id,
            declaration.WithFieldId(code, "auto:e/e/m:Id"), out _);
        Reject<ArgumentException>(() => StructureSchema.Sequence<Product[][], Product[]>("batches", inner, out _));
        Reject<ArgumentException>(() => StructureSchema.Define<Stock>("stock", b =>
        {
            b.Repeat("Left", x => x.Batches, products);
            b.Repeat("Right", x => x.Batches, products);
        }));
        var removed = StructureSchema.Sequence<Product[], Product>("removed", product.Without(code), out _);
        var reduced = StructureSchema.Define<Stock>("stock", b =>
        {
            b.Repeat("Batches", x => x.Batches, removed);
            b.Scalar("Count", x => x.Batches.Length);
        });
        Reject<ArgumentException>(() => reduced.WithFieldId(reduced.GetField<int>("Count"), "sku"));

        static void Verify<T>(StructureSchema<T> schema, StructureSelection<T> selection, T a, T equivalent, T changed,
            string id = "sku")
        {
            var saved = schema.Select(selection).SaveSelection();
            var restored = schema.RestoreSelection(saved);
            var snapshot = schema.ExportStructure(type => type.Name);
            if (schema.Compare(a, equivalent).HasChanges || restored.Compare(a, equivalent).HasChanges
                || restored.Compare(a, changed).Changes.Single() is not { Before.Value: "a", After.Value: "B" }
                || restored.Read(a).ForDisplay(new()).Values.Single().Text != "A"
                || !schema.TryGetField(schema.Id, id, out var field)
                || field.Contract is not { MeaningId: "product-code", ComparisonId: "fold" }
                || StructureDefinitionSnapshot.FromJson(snapshot.ToJson()).Compare(snapshot).Count != 0
                || restored.SaveSelection() != saved)
                throw new InvalidOperationException($"{schema.Id} で商品の比較・表示規則または固定 ID が変わりました。");
        }
    }

    private sealed record Pair(Label Left, Label Right);
    private sealed record Part(int Number, IReadOnlyList<Part> Children);

    private static void RejectAmbiguity()
    {
        var label = StructureSchema.Define<Label>("label", b =>
        {
            b.Scalar("Name", x => x.Name);
            b.Scalar("Code", x => x.Code);
        });
        var name = label.GetField<string>("Name");
        var code = label.GetField<string>("Code");
        var pinned = label.WithFieldId(name, "name");
        Reject<ArgumentException>(() => pinned.WithFieldId(code, "name"));
        Reject<ArgumentException>(() => pinned.Without(name).WithFieldId(code, "name"));
        Reject<ArgumentException>(() => label.WithFieldId(name, "auto:m:Code"));
        Reject<ArgumentException>(() => label.WithFieldId(name, "  "));
        Reject<ArgumentException>(() => label.WithFieldId(name, "\ud800"));
        var pair = StructureSchema.Define<Pair>("pair", b =>
        {
            b.Group("Left", x => x.Left, label);
            b.Group("Right", x => x.Right, label);
        });
        Reject<ArgumentException>(() => pair.WithFieldId(pair.GetField<string>("Left", "Name"), "name"));
        Reject<ArgumentException>(() => pair.WithFieldId(pair.GetField<string>("Right", "Name"), "name"));
        Reject<ArgumentException>(() => StructureSchema.Define<Pair>("pair", b =>
        {
            b.Group("Left", x => x.Left, pinned);
            b.Group("Right", x => x.Right, pinned);
        }));
        var recursive = StructureSchema.Define<Part>("parts", b =>
        {
            b.Scalar("Number", x => x.Number);
            b.RepeatSelf("Children", x => x.Children, x => x.Number);
        });
        Reject<ArgumentException>(() => recursive.WithFieldId(recursive.GetField<int>("Number"), "number"));
    }

    private static void Reject<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException("不正な定義または保存した選択を受け入れました。");
    }
}

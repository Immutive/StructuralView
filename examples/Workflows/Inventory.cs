using System.Globalization;
using Immutive.StructuralView;

namespace Workflows;

internal static class Inventory
{
    public static string Run(int input) => string.Join(" | ",
        PutAway(input), Recount(input), PickParts(input), Pack(input), CheckCarrier(input));

    private sealed record Bin(int Units);
    private readonly record struct Rack(string Code, Bin[,] Bins, int[,] Limits);
    private sealed record Depot(Rack? Dock, IReadOnlyCollection<Rack> Racks);

    private sealed record Network(Depot Local);

    private static string PutAway(int units)
    {
        var bin = StructureSchema.Define<Bin>("bin", b => b.Scalar("Units", x => x.Units));
        var rack = StructureSchema.Define("rack", (StructureBuilder<Rack> b) =>
            (b.Grid("Bins", x => x.Bins, bin), b.GridValues<int[,], int>("Limits", x => x.Limits)), out var grids);
        var (bins, limits) = grids;
        var depot = StructureSchema.Define("depot", (StructureBuilder<Depot> b) =>
            (b.Group("Dock", x => x.Dock, rack), b.Repeat("Racks", x => x.Racks, x => x.Code, rack)), out var fields);
        var (dock, racks) = fields;

        // Read the dock and rack A through the same coordinate system.
        // 入荷場と棚 A の同じ座標を調べる。
        var count = bin.GetField<int>("Units");
        StructureSelection<T> Quantity<T>(StructureGrid<T, Bin> grid) => grid.Cells.ByCoordinate(0, 1).Get(count);
        var target = racks.ByKey("A");
        var stock = bins.In(target);
        var capacity = limits.In(target);
        var selected = depot.Select(stock.Shape, capacity.Shape,
            Quantity(bins.In(dock)), Quantity(stock),
            capacity.Cells.ByCoordinate(0, 1).Get(limits.Cells.Element.GetField<int>()));
        static Rack Stock(string code, int quantity) =>
            new(code, new Bin[,] { { new(0), new(quantity) } }, new int[,] { { 50, 100 } });
        var snapshot = new Depot(Stock("dock", 5), [Stock("B", 0), Stock("A", units)]);
        var values = selected.Read(snapshot).Values.Select(v => v.Value).ToArray();
        if (values is not [object shape, object bounds, int incoming, int current, int limit] ||
            !shape.Equals(bounds) || current != units || incoming != 5 || limit != 100)
            throw new InvalidOperationException("Rack and receiving records do not agree.");

        // Build each route from the network down to the rack. Reuse the original grid on both routes.
        // 拠点網から棚までの経路を先に組み立てる。どちらの経路でも元の配列の宣言を使う。
        var network = StructureSchema.Define("network", (StructureBuilder<Network> b) =>
            b.Group("Local", n => n.Local, depot), out var local);
        var receiving = bins.In(local.GroupOf(dock));
        var storage = bins.In(local.Repeat(racks).ByKey("A"));
        var report = network.Select(Quantity(receiving), Quantity(storage)).Read(new Network(snapshot));
        if (!report.Values.Select(v => v.Value).SequenceEqual([incoming, current]))
            throw new InvalidOperationException("The network report must agree with the local depot.");
        return $"A[0,1] {current}/{limit}, accept {Math.Min(incoming, limit - current)} of {incoming}";
    }

    private sealed record Balance(string Sku, int Units);

    private static string Recount(int units)
    {
        // Scanner rows vary in length. Find the row by position and the ledger entry by SKU.
        // 読取機の行ごとに長さが違う。行は位置、台帳は商品コードで選ぶ。
        var row = StructureSchema.SequenceValues<int[], int>("bins", out var bins);
        var sheet = StructureSchema.Sequence<int[][], int[]>("rows", row, out var rows);
        var cells = rows.ByIndex(1).Repeat(bins);
        var counted = sheet.Select(cells.All().Get(bins.Element.GetField<int>()))
            .Read([[30], [units, 2]]).Values.Sum(v => (int)v.Value!);

        var balance = StructureSchema.Define<Balance>("balance", b => b.Scalar("Units", x => x.Units));
        var ledger = StructureSchema.Sequence<Balance[], Balance, string>("ledger", x => x.Sku, balance, out var items);
        var selected = ledger.Select(items.ByKey("A").Get(balance.GetField<int>("Units")));
        var recorded = (int)selected.Read([new("B", 30), new("A", 10)]).Values.Single().Value!;
        if (counted != units + 2 || recorded != 10) throw new InvalidOperationException("Wrong count sheet row.");
        return $"SKU A counted {counted}, adjustment {counted - recorded:+0;-0;0}";
    }

    private sealed record Part(string Code, int Units = 1, Assembly? Kit = null);
    private readonly record struct Assembly(Part Board, Part[,] Keys, Part[] Layers, Part[] Fasteners,
        Dictionary<string, Part> Cables);

    private static string PickParts(int kits)
    {
        // A component can itself be a kit. Finish both declarations before building the schema.
        // 部品自体がセットの場合もある。両方の宣言を終えてからスキーマを構築する。
        StructureDeclaration<Assembly> assembly = null!;
        var part = new StructureDeclaration<Part>("part", b =>
        {
            b.Scalar("Units", x => x.Units);
            b.GroupReference("Kit", x => x.Kit, assembly);
        });
        assembly = new("assembly", b =>
        {
            b.GroupReference("Board", x => x.Board, part);
            b.GridReference("Keys", x => x.Keys, part);
            b.RepeatReference("Layers", x => x.Layers, part);
            b.RepeatReference("Fasteners", x => x.Fasteners, x => x.Code, part);
            b.DictionaryReference<Dictionary<string, Part>, string, Part>("Cables", x => x.Cables, part);
        });

        var keypad = new Assembly(new("board"), new Part[,] { { new("up"), new("down") } },
            [new("membrane"), new("cover")], [new("screw", 4)], new() { ["power"] = new("USB") });
        var tree = part.Schema.Read(new Part("keypad", kits, keypad));
        // Count only the components inside a kit. The root quantity is the number of kits.
        // ルートの数量はセット数。内訳だけを足して 1 セットあたりの部品数を求める。
        int perKit = tree.Values.Where(v => v.Path.Count > 1 && v.Value is int).Sum(v => (int)v.Value!);
        if (perKit != 10) throw new InvalidOperationException("Incomplete keypad bill of materials.");
        return $"Keypads × {kits} need {perKit * kits} parts";
    }

    private sealed record Carton(string Label, int Units, IReadOnlyCollection<Carton> Layers,
        IReadOnlyCollection<Carton> Boxes);
    private readonly record struct Seal(string Code, int Units);
    private sealed record Load(IReadOnlyCollection<Carton> Cartons, Seal[] Seals);

    private static string Pack(int units)
    {
        // Layers follow stacking order. Inner cartons and seal records each have an identity.
        // 段は積み順、内箱と封印記録はそれぞれの識別子で照合する。
        var carton = StructureSchema.Define<Carton>("carton", b =>
        {
            b.Scalar("Units", x => x.Units);
            b.RepeatSelf("Layers", x => x.Layers);
            b.RepeatSelf("Boxes", x => x.Boxes, x => x.Label);
        });
        var manifest = StructureSchema.Define<Load>("load", b =>
        {
            b.Repeat("Cartons", x => x.Cartons, carton);
            b.RepeatValues<Seal[], Seal, string>("Seals", x => x.Seals, x => x.Code);
        });
        var layer = new Carton("top", 0, [], [new("red", units, [], []), new("blue", 2, [], [])]);
        var load = new Load([new("outer", 0, [layer], [])], [new("S7", units + 2)]);
        var values = manifest.Read(load).Values.Select(v => v.Value).ToArray();
        var seal = values.OfType<Seal>().Single();
        int packed = values.OfType<int>().Sum();
        if (packed != seal.Units) throw new InvalidOperationException($"Check seal {seal.Code}.");
        return $"Seal {seal.Code} verified for {packed} units";
    }

    [Flags]
    private enum Care { Upright = 1, Fragile = 2 }
    private sealed record Shipment(Care Required, Care? Confirmed, IReadOnlyList<Care?> Scans, HashSet<Care> Services);

    private static string CheckCarrier(int units)
    {
        // A missing scan and an empty list of handling instructions mean different things.
        // スキャン記録なしと取扱指定なしを区別する。
        var scan = StructureFlags.NullableSet<Care>("scan", out var scanBits);
        var service = StructureFlags.Set<Care>("service", out var serviceBits);
        var shipping = StructureSchema.Define("shipment", (StructureBuilder<Shipment> b) =>
        {
            var instructions = b.Flags("Required", x => x.Required);
            b.Flags("Confirmed", x => x.Confirmed);
            var scans = b.Repeat("Scans", x => x.Scans, scan);
            var services = b.Set("Services", x => x.Services, service);
            return (instructions, scans, services);
        }, out var fields);
        var (instructions, scans, services) = fields;
        var required = units > 5 ? Care.Upright | Care.Fragile : Care.Upright;
        var outgoing = new Shipment(required, required, [null, required], [Care.Upright, Care.Upright | Care.Fragile]);
        var pending = outgoing with { Confirmed = null };
        var audit = shipping.Compare(pending, outgoing).Changes.Single();
        var bit = scanBits.Element.GetField<Care>();
        var selected = shipping.Select(
            instructions.All().Get(instructions.Element.GetField<Care>()),
            scans.ByIndex(0).Repeat(scanBits).ByKey(Care.Upright).Get(bit),
            scans.ByIndex(1).Repeat(scanBits).All().Get(bit),
            services.ByKey(required).Repeat(serviceBits).All().Get(serviceBits.Element.GetField<Care>()));
        var checks = selected.Read(outgoing).Values.ToArray();
        Care Mask(int index) => checks.Where(v => v.SelectionIndex == index)
            .Aggregate((Care)0, (mask, v) => mask | (Care)v.Value!);
        var firstScan = checks.Single(v => v.SelectionIndex == 1);
        var requested = Mask(0);
        if (audit.Path[0].MemberId != "Confirmed" || firstScan.Status != StructureValueStatus.NullAncestor ||
            requested != required || Mask(2) != requested || Mask(3) != requested)
            throw new InvalidOperationException("Carrier or handling scan mismatch.");
        return $"Carrier confirmed {StructureFlags.Format(requested, CultureInfo.InvariantCulture)}";
    }
}

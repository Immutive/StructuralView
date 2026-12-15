using System.Reflection;
using OrderExample;
using Immutive.StructuralView;

// The assembly identity follows the major version, the file follows the package.
StructureSchema<Order> schema = Order.StructureSchema;
var assembly = schema.GetType().Assembly;
var package = Version.Parse(args.Single().Split('-', '+')[0]);
if (assembly.GetName().Version != new Version(package.Major, 0, 0, 0) ||
    assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version != $"{package}.0")
    throw new InvalidOperationException("パッケージと DLL のバージョンが一致しません。");

var order = new Order(new(1200m), [new(8, 25m, 1), new(7, 50m, 2)]);
var selected = schema.Select(Order.StructureFields.Lines.ByKey(7).UnitPrice);
StructureTree tree = selected.Read(order);
if (tree.Values.Single().Value is not 50m)
    throw new InvalidOperationException("明細 7 の単価が一致しません。");

// モデルのアセンブリで生成した Transform を利用側から型引数なしで呼ぶ。
var lines = Order.StructureFields.Lines;
var quote = schema.Transform(lines, line => line.Without(lines.Subtotal)
    .Extend(b => b.Scalar("Tax", item => item.UnitPrice / 10)));
if (quote.Read(order).Values.Single(v => v.Path is [_, { Key: 7 }, { MemberId: "Tax" }]).Value is not 5m)
    throw new InvalidOperationException("明細 7 の税額が一致しません。");

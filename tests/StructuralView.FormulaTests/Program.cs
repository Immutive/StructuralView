using System.Globalization;
using Immutive.StructuralView;
using Immutive.StructuralView.Formulas;
using StructuralView.FormulaTests;
using static StructuralView.FormulaTests.Assertions;

if (args is ["--save", var output]) { File.WriteAllText(output, Orders.Save()); return; }
if (args is ["--restore", var input]) { Orders.Restore(File.ReadAllText(input)); return; }

var fields = Line.StructureFields;
var scope = new FormulaScope<Line, decimal>(Line.StructureSchema, inputs =>
{
    inputs.Allow("unit-price", fields.UnitPrice);
    inputs.Allow("quantity", fields.Quantity);
});
var names = scope.Names(CultureInfo.GetCultureInfo("ja-JP"),
    field => field.MemberId == "UnitPrice" ? "単価" : "数量");
var rule = new Rule("gross/v1", "Gross", "JPY");
var gross = scope.Bind("ROUND([単価] * [数量] * 1.1, 2)", rule, names);
var value = gross.Evaluate(new Line(123.45m, 2));
Check(value == 271.59m);
Check(gross.StableText == "ROUND([unit-price] * [quantity] * 1.1, 2)");

Orders.Verify();
Arithmetic.Verify();
Conversions.Verify();
Console.WriteLine("PASS 四則演算、関数、丸め、演算エラーと入力制限");

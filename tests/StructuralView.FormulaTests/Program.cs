using System.Runtime.CompilerServices;
using Immutive.StructuralView.Formulas;

namespace StructuralView.FormulaTests;

internal static class Program
{
    public static void Main(string[] args)
    {
        if (args is ["--save", var output]) { File.WriteAllText(output, Orders.Save()); return; }
        if (args is ["--restore", var input]) { Orders.Restore(File.ReadAllText(input)); return; }
        Orders.Verify();
        Arithmetic.Verify();
        Conversions.Verify();
        Console.WriteLine("PASS 四則演算、関数、丸め、演算エラーと入力制限");
    }

    internal static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? assertion = null)
    {
        if (!condition) throw new InvalidOperationException(assertion);
    }

    internal static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    internal static FormulaException Reject(Fault expected, Action action)
    {
        var result = Throws<FormulaException>(action);
        Check(result.Fault == expected);
        return result;
    }
}

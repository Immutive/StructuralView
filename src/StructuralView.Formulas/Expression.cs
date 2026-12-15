using System.Globalization;
using System.Numerics;
using System.Text;

namespace Immutive.StructuralView.Formulas;

internal enum Fault
{
    Syntax, Limit, UnknownFunction, Arity, Unsupported, UnknownField, Ambiguous,
    Missing, DivideByZero, Domain, NonFinite, Overflow, PrecisionLoss
}

internal sealed class FormulaException(Fault fault, int offset, string[]? candidates = null)
    : Exception($"{fault} (offset {offset})")
{
    internal Fault Fault => fault;
    internal int Offset => offset;
    internal IReadOnlyList<string> Candidates { get; } =
        candidates is null ? Array.Empty<string>() : Array.AsReadOnly(candidates);
}

internal readonly record struct Reference(string Name, bool ExplicitId, int Offset, int Length);

/// <summary>式の構築時だけ字句を解析し、実行時は数値と演算だけを扱う。</summary>
internal sealed class Expression<T> where T : unmanaged, IFloatingPoint<T>
{
    internal const MidpointRounding Rounding = MidpointRounding.AwayFromZero;
    internal const int MaxLength = 512;
    private const int MaxDepth = 16, MaxSteps = 128;
    private enum Op
    {
        Number, Input, Negate, Add, Subtract, Multiply, Divide,
        Abs, Sign, Min, Max, Clamp, Round, Floor, Ceiling, Truncate,
        Pow, Sqrt, Cbrt, Exp, Log, Log2, Log10, Sin, Cos, Tan, Asin, Acos, Atan,
        Atan2, Sinh, Cosh, Tanh, Asinh, Acosh, Atanh
    }

    private readonly record struct Step(Op Code, int Offset, int Arguments, int Slot, T Number);
    private readonly Step[] program;
    private readonly string source;
    private readonly (Reference Token, int Slot)[] references;
    private readonly int stackSize;

    internal Expression(string source, Func<Reference, int> resolve)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(resolve);
        if (typeof(T) != typeof(double) && typeof(T) != typeof(decimal))
            throw new NotSupportedException(typeof(T).Name);
        if (source.Length > MaxLength) throw new FormulaException(Fault.Limit, MaxLength);
        this.source = source;
        var parser = new Parser(source, resolve);
        parser.Parse();
        program = parser.Steps.ToArray();
        references = parser.References.ToArray();
        stackSize = parser.Peak;
    }

    // 参照だけを書き換える。翻訳名や演算子を含むラベルを再解析しない。
    internal string Format(Func<int, string> token)
    {
        var output = new StringBuilder();
        int from = 0;
        foreach (var (field, slot) in references)
        {
            var replacement = token(slot);
            if (replacement.Length > MaxLength - output.Length - (field.Offset - from))
                throw new FormulaException(Fault.Limit, field.Offset);
            output.Append(source, from, field.Offset - from).Append(replacement);
            from = field.Offset + field.Length;
        }
        if (source.Length - from > MaxLength - output.Length)
            throw new FormulaException(Fault.Limit, MaxLength);
        return output.Append(source, from, source.Length - from).ToString();
    }

    // 順序と単項マイナスを残し、空白、余分な括弧、数値の表記差を取り除く。
    internal string[] Normalize() => program.Select(step => step.Code switch
    {
        Op.Number => step.Number.ToString(typeof(T) == typeof(decimal) ? "G29" : "R", CultureInfo.InvariantCulture),
        Op.Input => "$" + step.Slot.ToString(CultureInfo.InvariantCulture),
        _ => step.Code.ToString()
    }).ToArray();

    internal T Evaluate(ReadOnlySpan<T> inputs)
    {
        Span<T> stack = stackalloc T[stackSize];
        var count = 0;
        foreach (ref readonly var step in program.AsSpan())
        {
            count -= step.Arguments;
            T result;
            try
            {
                result = step.Code switch
                {
                    Op.Number => step.Number,
                    Op.Input => (uint)step.Slot < (uint)inputs.Length
                        ? inputs[step.Slot] : throw new FormulaException(Fault.Missing, step.Offset),
                    Op.Negate => -stack[count],
                    Op.Add => stack[count] + stack[count + 1],
                    Op.Subtract => stack[count] - stack[count + 1],
                    Op.Multiply => stack[count] * stack[count + 1],
                    Op.Divide when T.IsZero(stack[count + 1]) => throw new FormulaException(Fault.DivideByZero, step.Offset),
                    Op.Divide => stack[count] / stack[count + 1],
                    Op.Abs => T.Abs(stack[count]),
                    Op.Sign => T.CreateChecked(T.Sign(stack[count])),
                    Op.Min => T.Min(stack[count], stack[count + 1]),
                    Op.Max => T.Max(stack[count], stack[count + 1]),
                    Op.Clamp => T.Clamp(stack[count], stack[count + 1], stack[count + 2]),
                    Op.Round => Round(stack[count], stack[count + 1], step.Offset),
                    Op.Floor => T.Floor(stack[count]),
                    Op.Ceiling => T.Ceiling(stack[count]),
                    Op.Truncate => T.Truncate(stack[count]),
                    Op.Pow when T.IsZero(stack[count]) && stack[count + 1] < T.Zero
                        => throw new FormulaException(Fault.Domain, step.Offset),
                    _ => Transcendental(step.Code, stack[count..])
                };
            }
            catch (OverflowException) { throw new FormulaException(Fault.Overflow, step.Offset); }
            catch (ArgumentException) { throw new FormulaException(Fault.Domain, step.Offset); }
            if (!T.IsFinite(result))
            {
                var fault = step.Code switch
                {
                    Op.Input => Fault.NonFinite,
                    Op.Log or Op.Log2 or Op.Log10 or Op.Atanh => Fault.Domain,
                    _ => T.IsNaN(result) ? Fault.Domain : Fault.Overflow
                };
                throw new FormulaException(fault, step.Offset);
            }
            stack[count++] = result;
        }
        return stack[0];
    }

    private static T Round(T value, T digits, int offset)
    {
        if (!T.IsInteger(digits) || digits < T.Zero || digits > T.CreateChecked(typeof(T) == typeof(decimal) ? 28 : 15))
            throw new FormulaException(Fault.Domain, offset);
        return T.Round(value, int.CreateChecked(digits), Rounding);
    }

    // decimal はここへ到達させない。暗黙の double への変換を行わない。
    private static T Transcendental(Op op, ReadOnlySpan<T> args)
    {
        var x = double.CreateChecked(args[0]);
        return T.CreateChecked(op switch
        {
            Op.Pow => Math.Pow(x, double.CreateChecked(args[1])),
            Op.Sqrt => Math.Sqrt(x),
            Op.Cbrt => Math.Cbrt(x),
            Op.Exp => Math.Exp(x),
            Op.Log => Math.Log(x),
            Op.Log2 => Math.Log2(x),
            Op.Log10 => Math.Log10(x),
            Op.Sin => Math.Sin(x),
            Op.Cos => Math.Cos(x),
            Op.Tan => Math.Tan(x),
            Op.Asin => Math.Asin(x),
            Op.Acos => Math.Acos(x),
            Op.Atan => Math.Atan(x),
            Op.Atan2 => Math.Atan2(x, double.CreateChecked(args[1])),
            Op.Sinh => Math.Sinh(x),
            Op.Cosh => Math.Cosh(x),
            Op.Tanh => Math.Tanh(x),
            Op.Asinh => Math.Asinh(x),
            Op.Acosh => Math.Acosh(x),
            Op.Atanh => Math.Atanh(x),
            _ => throw new InvalidOperationException()
        });
    }

    private sealed class Parser(string source, Func<Reference, int> resolve)
    {
        // decimal 対応を関数ごとに明示し、列挙値の順番や暗黙の double 変換に依存させない。
        private readonly record struct Function(Op Code, int Arity, bool SupportsDecimal = false);
        private static readonly Dictionary<string, Function> Functions = new(StringComparer.OrdinalIgnoreCase)
        {
            ["abs"] = new(Op.Abs, 1, true), ["sign"] = new(Op.Sign, 1, true), ["min"] = new(Op.Min, 2, true),
            ["max"] = new(Op.Max, 2, true), ["clamp"] = new(Op.Clamp, 3, true), ["round"] = new(Op.Round, 2, true),
            ["floor"] = new(Op.Floor, 1, true), ["ceiling"] = new(Op.Ceiling, 1, true), ["truncate"] = new(Op.Truncate, 1, true),
            ["pow"] = new(Op.Pow, 2), ["sqrt"] = new(Op.Sqrt, 1), ["cbrt"] = new(Op.Cbrt, 1),
            ["exp"] = new(Op.Exp, 1), ["log"] = new(Op.Log, 1), ["log2"] = new(Op.Log2, 1),
            ["log10"] = new(Op.Log10, 1), ["sin"] = new(Op.Sin, 1), ["cos"] = new(Op.Cos, 1),
            ["tan"] = new(Op.Tan, 1), ["asin"] = new(Op.Asin, 1), ["acos"] = new(Op.Acos, 1),
            ["atan"] = new(Op.Atan, 1), ["atan2"] = new(Op.Atan2, 2), ["sinh"] = new(Op.Sinh, 1),
            ["cosh"] = new(Op.Cosh, 1), ["tanh"] = new(Op.Tanh, 1), ["asinh"] = new(Op.Asinh, 1),
            ["acosh"] = new(Op.Acosh, 1), ["atanh"] = new(Op.Atanh, 1)
        };

        internal List<Step> Steps { get; } = [];
        internal List<(Reference Token, int Slot)> References { get; } = [];
        internal int Peak { get; private set; }
        private int index, size;

        internal void Parse()
        {
            Sum(0);
            if (Peek() != '\0' || index != source.Length || size != 1)
                throw new FormulaException(Fault.Syntax, index);
        }

        private void Emit(Op code, int at, int arity, int slot = 0, T number = default)
        {
            if (Steps.Count == MaxSteps) throw new FormulaException(Fault.Limit, at);
            Steps.Add(new(code, at, arity, slot, number));
            size += 1 - arity;
            Peak = Math.Max(Peak, size);
        }

        private char Current => index < source.Length ? source[index] : '\0';
        private char Peek()
        {
            while (char.IsWhiteSpace(Current)) index++;
            return Current;
        }

        private bool Take(char token)
        {
            if (Peek() != token) return false;
            index++;
            return true;
        }

        private void Sum(int depth)
        {
            Product(depth);
            while (Peek() is '+' or '-')
            {
                var at = index++;
                Product(depth);
                Emit(source[at] == '+' ? Op.Add : Op.Subtract, at, 2);
            }
        }

        private void Product(int depth)
        {
            Operand(depth);
            while (Peek() is '*' or '/')
            {
                var at = index++;
                Operand(depth);
                Emit(source[at] == '*' ? Op.Multiply : Op.Divide, at, 2);
            }
        }

        private void Operand(int depth)
        {
            var c = Peek();
            var at = index;
            if (depth > MaxDepth) throw new FormulaException(Fault.Limit, at);
            if (Take('('))
            {
                Sum(depth + 1);
                if (!Take(')')) throw new FormulaException(Fault.Syntax, index);
            }
            else if (Take('-') || Take('+'))
            {
                Operand(depth + 1);
                if (c == '-') Emit(Op.Negate, at, 1);
            }
            else if (char.IsAsciiDigit(c) || c == '.')
            {
                while (char.IsAsciiDigit(Current)) index++;
                if (Current == '.')
                {
                    index++;
                    while (char.IsAsciiDigit(Current)) index++;
                    if (index == at + 1 || Current == '.') throw new FormulaException(Fault.Syntax, at);
                }
                var literal = source.AsSpan(at, index - at);
                if (!T.TryParse(literal, NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out T value))
                    throw new FormulaException(Fault.Overflow, at);
                if (!T.IsFinite(value)) throw new FormulaException(Fault.NonFinite, at);
                if (typeof(T) == typeof(decimal) && !IsExactDecimal(literal, value))
                    throw new FormulaException(Fault.PrecisionLoss, at);
                Emit(Op.Number, at, 0, number: value);
            }
            else if (c is '[' or '@')
            {
                if (c == '@') index++;
                if (Current != '[') throw new FormulaException(Fault.Syntax, at);
                var name = ReadBracket(at);
                Input(new(name, c == '@', at, index - at));
            }
            else if (char.IsAsciiLetter(c) || c == '_')
            {
                while (char.IsAsciiLetterOrDigit(Current) || Current == '_') index++;
                string name = source[at..index];
                var length = index - at;
                if (!Take('(')) Input(new(name, false, at, length));
                else
                {
                    if (!Functions.TryGetValue(name, out var f)) throw new FormulaException(Fault.UnknownFunction, at);
                    if (typeof(T) == typeof(decimal) && !f.SupportsDecimal)
                        throw new FormulaException(Fault.Unsupported, at);
                    int count = 0;
                    if (!Take(')'))
                    {
                        do { Sum(depth + 1); count++; } while (Take(','));
                        if (!Take(')')) throw new FormulaException(Fault.Syntax, index);
                    }
                    if (count != f.Arity) throw new FormulaException(Fault.Arity, at);
                    Emit(f.Code, at, count);
                }
            }
            else throw new FormulaException(Fault.Syntax, at);
        }

        // decimal.TryParse は末尾の桁を丸めても成功する。ROUND の直前に中点が
        // 変わらないよう、符号を除いた十進表記を比較する。無意味なゼロは許可する。
        private static bool IsExactDecimal(ReadOnlySpan<char> literal, T value)
        {
            Span<char> buffer = stackalloc char[32];
            return value.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture) &&
                TrimZeros(literal).SequenceEqual(TrimZeros(buffer[..written]));

            static ReadOnlySpan<char> TrimZeros(ReadOnlySpan<char> number)
            {
                number = number.TrimStart('0');
                return number.Contains('.') ? number.TrimEnd('0').TrimEnd('.') : number;
            }
        }

        private string ReadBracket(int at)
        {
            index++;
            var name = new StringBuilder();
            while (index < source.Length)
            {
                char c = source[index++];
                if (c == ']')
                {
                    if (Current != ']')
                    {
                        if (name.Length == 0) break;
                        return name.ToString();
                    }
                    index++;
                }
                name.Append(c);
            }
            throw new FormulaException(Fault.Syntax, at);
        }

        private void Input(Reference token)
        {
            int slot = resolve(token);
            References.Add((token, slot));
            Emit(Op.Input, token.Offset, 0, slot);
        }
    }
}

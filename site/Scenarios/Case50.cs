// Input: Start time in minutes | 開始時刻（分）
// Try: Compare 7 and 33 against an end time of 20. | 終了時刻を20分に固定し、開始時刻を7分と33分に変えてください。
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Immutive.StructuralView;

namespace Scenarios.Case50;

[GenerateStructureSchema("window"), GenerateStructureValidation, GenerateStructureEdits]
internal sealed partial class Window
{
    [Range(1, 99)]
    public int Start { get; }
    public int End { get; }

    public Window(int start, int end)
    {
        if (!Ordered(start, end)) throw new ArgumentOutOfRangeException(nameof(start));
        Start = start;
        End = end;
    }

    [StructureRule(nameof(Start), nameof(End), Code = "InvalidRange", ErrorMessage = "Start must precede end")]
    private static bool Ordered(int start, int end) => start < end;
}

public static class Example
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Window))]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Window metadata is explicitly preserved.")]
    public static string Run(int input)
    {
        var schema = Window.StructureSchema;
        var original = new Window(1, 20);
        if (!schema.Validate(original).IsValid) throw new InvalidOperationException();
        var edit = schema.BeginEdit(original);
        edit.EnableValidation();
        edit.Fields.Start.Set(input);
        // No invalid Window is created when the user types 33.
        // 33 を入力しても不正な Window を構築しない。
        StructureValidationResult result = edit.Validation!;
        if (result.IsValid) return $"{input} < 20 · OK";
        StructureViolation issue = result.Issues.Single();
        return $"{input} ≥ 20 · {issue.Code} · {string.Join(", ", issue.Targets)}";
    }
}

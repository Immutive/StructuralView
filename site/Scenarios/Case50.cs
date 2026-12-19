// Input: Start time in minutes | 開始時刻（分）
// Try: Compare 7 and 33 against an end time of 20. | 終了時刻を20分に固定し、開始時刻を7分と33分に変えてください。
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Immutive.StructuralView;

namespace Scenarios.Case50;

[GenerateStructureSchema("window"), GenerateStructureValidation]
internal sealed partial record Window([property: Range(1, 99)] int Start, int End)
{
    [StructureRule(nameof(Start), nameof(End), Code = "InvalidRange", ErrorMessage = "Start must precede end")]
    private static bool Ordered(int start, int end) => start < end;
}

public static class Example
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Window))]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Window metadata is explicitly preserved.")]
    public static string Run(int input)
    {
        var window = new Window(input, 20);
        StructureValidationResult result = Window.StructureSchema.Validate(window);
        if (result.IsValid) return $"{input} < 20 · OK";
        StructureViolation issue = result.Issues.Single();
        return $"{input} ≥ 20 · {issue.Code} · {string.Join(", ", issue.Targets)}";
    }
}

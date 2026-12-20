// Input: Start time in minutes | 開始時刻（分）
// Try: Try 7 and 33 with an end time of 20. Switch languages to see the same two targets. | 終了20に対して開始7と33を試します。言語を切り替えてもエラーが指す2項目は同じです。
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Diagnostics.CodeAnalysis;
using Immutive.StructuralView;

namespace Scenarios.Case50;

internal sealed class WindowText;

[StructureDisplayResource(typeof(WindowText))]
[GenerateStructureSchema("window"), GenerateStructureEdits]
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
        WindowEditSession edit = schema.BeginEdit(original);
        edit.Fields.Start.Set(input);
        // No invalid Window is created when the user types 33.
        // 33 を入力しても不正な Window を構築しない。
        StructureValidationResult result = edit.Validation!;
        if (result.IsValid) return $"{input} < 20 · OK";
        StructureViolation issue = result.Issues.Single();
        if (!issue.Paths.Select(path => path.LastSegment?.MemberId).SequenceEqual([nameof(Window.Start), nameof(Window.End)]))
            throw new InvalidOperationException();
        var language = CultureInfo.CurrentUICulture;
        var message = issue.GetMessage(language);
        if (edit.Problems.Count != issue.Targets.Count || edit.Problems.Any(p => p.GetMessage(language) != message))
            throw new InvalidOperationException();
        return $"{input} ≥ 20 · {message}\n{issue.Code} · {string.Join(", ", issue.Targets)}";
    }
}

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Immutive.StructuralView.Generator;

/// <summary>選択を作る呼び出しの直後に完全なスキーマを必要とする操作を検出します。</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StructureSelectionAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor CompleteRequired = new(
        "SVGEN006", "完全なスキーマを使う操作です",
        "'{0}' には '{1}' を呼ぶ前の完全なスキーマを渡してください。",
        "StructuralView", DiagnosticSeverity.Warning, true);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(CompleteRequired);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(CheckChain, SyntaxKind.InvocationExpression);
    }

    private static void CheckChain(SyntaxNodeAnalysisContext context)
    {
        // Inspect immediate chains only. A local may have been reassigned, or be a complete schema.
        // 直接の連鎖だけを調べる。ローカル変数は再代入などで完全な定義に変わる場合がある。
        var call = (InvocationExpressionSyntax)context.Node;
        if (call.Expression is not MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax first } access ||
            first.Expression is not MemberAccessExpressionSyntax start ||
            start.Name.Identifier.ValueText is not ("Select" or "RestoreSelection" or "RestoreSelectionParts"))
            return;

        if (context.SemanticModel.GetSymbolInfo(first, context.CancellationToken).Symbol is not IMethodSymbol selection ||
            selection.ContainingType is not { Name: "StructureSchema", Arity: 1 } ||
            selection.ContainingAssembly.Name != "Immutive.StructuralView" ||
            selection.ContainingNamespace.ToDisplayString() != "Immutive.StructuralView" ||
            context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol method)
            return;

        var requiresComplete = SymbolEqualityComparer.Default.Equals(method.ContainingType, selection.ContainingType)
            ? method.Name is "Select" or "RestoreSelection" or "RestoreSelectionParts" or "GetSelection"
                or "Extend" or "ExtendRoot" or "ExtendShared" or "ExtendAll" or "MapSource" or "WithKey"
                or "Without" or "Transform" or "WithFieldId" or "WithContract" or "WithComparer" or "WithFormat"
                or "WithVariant" or "WithVariantComparer" or "WithVariantFormat"
                || method.Name == "GetRepeat" && method.Parameters.Length == 1 && method.Parameters[0].Type.Name == "StructureRepeat"
            : method.ReducedFrom != null &&
              ((method.Name == "Validate" && method.ContainingAssembly.Name == "Immutive.StructuralView.Validation" &&
                method.ContainingType.Name == "StructureValidation") ||
               (method.Name == "BeginEdit" && method.ReturnType.BaseType is { Name: "EditSession" } session &&
                session.ContainingAssembly.Name == "Immutive.StructuralView.Editing"));
        if (requiresComplete)
            context.ReportDiagnostic(Diagnostic.Create(CompleteRequired, access.Name.GetLocation(), method.Name, selection.Name));
    }
}

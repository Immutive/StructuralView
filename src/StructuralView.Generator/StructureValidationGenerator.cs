using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Immutive.StructuralView.Generator;

[Generator(LanguageNames.CSharp)]
public sealed class StructureValidationGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Invalid = new("SVGEN005", "Invalid validation rule",
        "{0}", "StructuralView", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(context.SyntaxProvider.ForAttributeWithMetadataName(
            "Immutive.StructuralView.GenerateStructureValidationAttribute",
            static (node, _) => node is TypeDeclarationSyntax, static (ctx, _) => ctx), Emit);
    }

    private static void Emit(SourceProductionContext output, GeneratorAttributeSyntaxContext syntax)
    {
        var type = (INamedTypeSymbol)syntax.TargetSymbol;
        if (type.ContainingType != null || type.IsGenericType || type.IsStatic || type.IsFileLocal ||
            !((TypeDeclarationSyntax)syntax.TargetNode).Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            Error(type, "Use a top-level non-generic partial class or record.");
            return;
        }
        var code = new StringBuilder("#nullable enable\n");
        if (!type.ContainingNamespace.IsGlobalNamespace)
            code.Append("namespace ").Append(type.ContainingNamespace.ToDisplayString()).AppendLine(";");
        code.Append(type.IsRecord ? "partial record @" : "partial class @").Append(type.Name).AppendLine(" {");
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            var attribute = method.GetAttributes().FirstOrDefault(a =>
                a.AttributeClass?.ToDisplayString() == "Immutive.StructuralView.StructureRuleAttribute");
            if (attribute == null) continue;
            if (!method.IsStatic || method.IsGenericMethod || type.GetMembers("__SVValidate_" + method.Name).Length != 0 || method.MethodKind != MethodKind.Ordinary ||
                method.ReturnType.SpecialType != SpecialType.System_Boolean || method.Parameters.Length == 0 ||
                method.Parameters.Any(p => p.RefKind != RefKind.None) || type.GetMembers(method.Name).Length != 1 ||
                attribute.ConstructorArguments.Length != 1 || attribute.ConstructorArguments[0].IsNull ||
                attribute.ConstructorArguments[0].Values.Length != method.Parameters.Length)
            {
                Error(method, "A rule must be an unambiguous static bool method with one value parameter per member.");
                continue;
            }
            var names = attribute.ConstructorArguments[0].Values;
            var args = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var member = type.GetMembers(names[i].Value as string ?? "").FirstOrDefault();
                var value = member switch
                {
                    IPropertySymbol { IsIndexer: false, GetMethod.DeclaredAccessibility: Accessibility.Public } p => p.Type,
                    IFieldSymbol f => f.Type,
                    _ => null
                };
                if (member == null || member.IsStatic || member.DeclaredAccessibility != Accessibility.Public ||
                    value == null || value.IsRefLikeType ||
                    !SymbolEqualityComparer.Default.Equals(value, method.Parameters[i].Type) ||
                    member.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Immutive.StructuralView.StructureSchemaIgnoreAttribute"))
                {
                    Error(method, $"Parameter {i + 1} requires a matching readable schema member.");
                    break;
                }
                args[i] = "(" + value.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ")args[" + i + "]!";
            }
            if (args.Any(a => a == null)) continue;
            // The edit runtime can validate an unchanged immutable row without boxing its inputs.
            // 未変更の行では、候補値の配列を作らず型付きのまま規則を呼ぶ。
            if (type.IsSealed && type.GetMembers("__SVRow_" + method.Name).Length == 0 &&
                names.All(n => SyntaxFacts.IsValidIdentifier((string)n.Value!)))
            {
                code.AppendLine("[global::System.Runtime.CompilerServices.CompilerGenerated]");
                code.Append("private static bool __SVRow_").Append(method.Name)
                    .Append("(@").Append(type.Name).Append(" row) => @").Append(method.Name).Append("(")
                    .Append(string.Join(", ", names.Select(n => "row.@" + n.Value))).AppendLine(");");
            }
            code.AppendLine("[global::System.Runtime.CompilerServices.CompilerGenerated]");
            code.Append("private static bool __SVValidate_").Append(method.Name)
                .Append("(object?[] args) => @").Append(method.Name).Append("(")
                .Append(string.Join(", ", args)).AppendLine(");");
        }
        output.AddSource(type.ToDisplayString() + ".Validation.g.cs", code.AppendLine("}").ToString());
        void Error(ISymbol symbol, string message) =>
            output.ReportDiagnostic(Diagnostic.Create(Invalid, symbol.Locations.FirstOrDefault(), message));
    }
}

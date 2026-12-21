using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;
using System.Collections.Generic;
using System.Linq;
using System;
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ImmutabilityAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Mutable=new("IMM001","Mutable state","{0} contains mutable state","Immutability",DiagnosticSeverity.Warning,true);
    private static readonly DiagnosticDescriptor Unknown=new("IMM002","Unverified state","{0} contains state whose immutability is unknown","Immutability",DiagnosticSeverity.Warning,true);
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics=>[Mutable,Unknown];
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start=>{
            var compilation=start.Compilation;
            var marker=compilation.GetTypeByMetadataName("ImmutableAttribute");
            var list=compilation.GetTypeByMetadataName("System.Collections.Generic.List`1");
            var dictionary=compilation.GetTypeByMetadataName("System.Collections.Generic.Dictionary`2");
            var set=compilation.GetTypeByMetadataName("System.Collections.Generic.HashSet`1");
            var date=compilation.GetSpecialType(SpecialType.System_Object).ContainingAssembly.GetTypeByMetadataName("System.DateOnly");
            var array=compilation.GetTypeByMetadataName("System.Collections.Immutable.ImmutableArray`1");
            bool Marked(INamedTypeSymbol t)=> t.GetAttributes().Any(a=>marker!=null && SymbolEqualityComparer.Default.Equals(a.AttributeClass,marker));
            start.RegisterSymbolAction(ctx=>{
                var t=(INamedTypeSymbol)ctx.Symbol;
                if(!Marked(t)) return;
                var state=Inspect(t,new(SymbolEqualityComparer.Default));
                if(state!=0) ctx.ReportDiagnostic(Diagnostic.Create(state==2?Mutable:Unknown,t.Locations[0],t.Name));
            },SymbolKind.NamedType);
            // 0 verified within this field model, 1 unknown, 2 mutable
            int Inspect(ITypeSymbol symbol,HashSet<ITypeSymbol> path)
            {
                if(symbol.TypeKind==TypeKind.Enum || SymbolEqualityComparer.Default.Equals(symbol,date)) return 0;
                if(symbol.SpecialType is SpecialType.System_Boolean or SpecialType.System_Decimal or SpecialType.System_Int32 or SpecialType.System_String) return 0;
                if(symbol is IArrayTypeSymbol) return 2;
                if(symbol is not INamedTypeSymbol t) return 1;
                if(SymbolEqualityComparer.Default.Equals(t.OriginalDefinition,list) || SymbolEqualityComparer.Default.Equals(t.OriginalDefinition,dictionary) || SymbolEqualityComparer.Default.Equals(t.OriginalDefinition,set)) return 2;
                if(t.OriginalDefinition.SpecialType==SpecialType.System_Nullable_T || SymbolEqualityComparer.Default.Equals(t.OriginalDefinition,array)) return Inspect(t.TypeArguments[0],path);
                if(!Marked(t)||!t.IsSealed||t.BaseType?.SpecialType!=SpecialType.System_Object) return 1;
                if(path.Count>=64) return 1;
                if(!path.Add(t)) return 0;
                int state=0;
                foreach(var f in t.GetMembers().OfType<IFieldSymbol>().Where(f=>!f.IsStatic))
                    state=Math.Max(state,f.IsReadOnly ? Inspect(f.Type,path) : 2);
                path.Remove(t);
                return state;
            }
        });
    }
}

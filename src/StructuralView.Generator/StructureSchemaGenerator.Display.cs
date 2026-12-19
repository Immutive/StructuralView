using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Immutive.StructuralView.Engine;
using Microsoft.CodeAnalysis;

namespace Immutive.StructuralView.Generator;

public sealed partial class StructureSchemaGenerator
{
    private sealed partial class Member
    {
        internal string? DisplayOptions { get; set; }
        internal List<string>? Resources { get; set; }
    }

    // 同じ Builder で他の項目を登録しても、この項目の規則は引き継がない。
    private static void AppendDisplay(StringBuilder b, Member member)
    {
        if (member.DisplayOptions is null && member.Resources is null) return;
        b.Append("WithDisplayDefaults(new() { ").Append(member.DisplayOptions).Append(" }");
        if (member.Resources is not null)
            foreach (var key in member.Resources) b.Append(", ").Append(key);
        b.Append(").");
    }

    private sealed partial class ModelGraph
    {
        internal DisplayFiles Files { get; set; } = null!;

        private static AttributeData? DefaultResource(ISymbol member)
            => Attribute(member.ContainingType, "StructuralResource")
                ?? Attribute(member.ContainingType, "StructureDisplayResource")
                ?? Attribute(member.ContainingAssembly, "StructuralResource")
                ?? Attribute(member.ContainingAssembly, "StructureDisplayResource");

        private static INamedTypeSymbol? ResourceType(AttributeData? resource)
            => resource?.ConstructorArguments.FirstOrDefault().Value as INamedTypeSymbol;

        private void ConfigureDisplay(Member member)
        {
            var symbol = member.Symbol;
            if (Attribute(symbol, "StructureDisplay") is not { } display) return;
            bool flatten = Named(display, "Flatten") is true;
            var separator = Named(display, "FlattenSeparator") as string;
            var key = Named(display, "FlattenSeparatorKey") as string;
            var resource = Named(display, "FlattenSeparatorResourceType") as INamedTypeSymbol;
            var shape = Named(display, "CollectionDisplay") as int? ?? 0;
            if ((flatten && member.Kind != Kind.Group) || (!flatten && (separator is not null || key is not null)) ||
                (key is null && resource is not null))
            {
                Error(InvalidContract, symbol, "Flatten はグループに指定してください。区切りの設定には Flatten が、リソース型の指定にはキーが必要です。");
                return;
            }
            if (shape is < 0 or > 2 || shape == 1 && member.Kind != Kind.KeyedSequence &&
                (member.Kind != Kind.Repeat || member.Child?.Key is null) ||
                shape == 2 && member.Kind is not (Kind.Dictionary or Kind.DictionaryValues))
            {
                Error(InvalidContract, symbol, "CollectionDisplay.List はキー付き一覧に、Entries は辞書に指定してください。");
                return;
            }
            var options = new List<string>();
            if (Named(display, "Hidden") is true) options.Add("Hidden = true");
            if (flatten) options.Add("Flatten = true");
            if (shape != 0)
                options.Add("CollectionDisplay = " + Api + "StructureCollectionDisplay." + (shape == 1 ? "List" : "Entries"));
            if (separator is not null) options.Add("FlattenSeparator = " + Literal(separator));
            if (key is not null)
            {
                resource ??= ResourceType(DefaultResource(symbol));
                if (resource is null || !CanReference(resource) || string.IsNullOrWhiteSpace(key))
                {
                    Error(InvalidContract, symbol, "区切りの翻訳には参照可能なリソース型と空白以外のキーが必要です。");
                    return;
                }
                ValidateTranslation(symbol, resource, key, separator: true);
                options.Add("FlattenSeparatorKey = " + Literal(key));
                options.Add("FlattenSeparatorResourceType = typeof(" + TypeName(resource) + ")");
            }
            member.DisplayOptions = string.Join(", ", options);
        }

        private string? DisplayResource(Member member, ISymbol symbol, AttributeData? display)
        {
            var individual = Attribute(symbol, "StructureDisplayResourceKey");
            if (Attribute(symbol, "StructureDisplayName") is not null ||
                Named(display, "Name") is not null || Named(display, "ResourceType") is not null)
            {
                if (individual is not null)
                    Error(InvalidContract, symbol, "個別の翻訳キーと別の表示名は同時に指定できません。");
                if (Attribute(symbol, "StructureDisplayName") is null &&
                    Named(display, "ResourceType") is INamedTypeSymbol type && Named(display, "Name") is string name)
                    Require(member, symbol, type, name);
                return null;
            }
            var defaults = DefaultResource(symbol);
            if (defaults is null && individual is null) return null;
            var resource = Named(individual, "ResourceType") as INamedTypeSymbol ?? ResourceType(defaults);
            if (resource is null || !CanReference(resource))
            {
                Error(InvalidContract, symbol, "翻訳には生成コードから参照できるリソース型を指定してください。");
                return null;
            }
            string key;
            if (individual is not null)
            {
                if (individual.ConstructorArguments.FirstOrDefault().Value is not string explicitKey ||
                    string.IsNullOrWhiteSpace(explicitKey))
                {
                    Error(InvalidContract, symbol, "翻訳キーには空白以外の文字を指定してください。");
                    return null;
                }
                key = explicitKey;
            }
            else
            {
                var pattern = defaults!.NamedArguments.Any(p => p.Key == "KeyPattern")
                    ? Named(defaults, "KeyPattern") as string : DisplayResourcePattern.Default;
                var owner = symbol.ContainingType;
                var ns = owner.ContainingNamespace;
                string id = symbol.ContainingType.TypeKind == TypeKind.Enum ? symbol.Name : member.Id;
                try
                {
                    key = DisplayResourcePattern.Key(pattern, owner.Name, symbol.Name, id,
                        ns.IsGlobalNamespace ? "" : ns.ToDisplayString().Replace("@", ""));
                }
                catch (ArgumentException ex)
                {
                    Error(InvalidContract, symbol, "翻訳キーの規則を確認してください。" + ex.Message);
                    return null;
                }
                var identity = (TypeName(resource), key);
                if (Files.AutomaticKeys.TryGetValue(identity, out var previous) &&
                    !SymbolEqualityComparer.Default.Equals(previous.OriginalDefinition, symbol.OriginalDefinition))
                    Error(InvalidContract, symbol, $"{resource} の翻訳キー '{key}' が {symbol} と {previous} で重複しています。共用する場合は StructureDisplayResourceKey で指定してください。");
                else Files.AutomaticKeys[identity] = symbol;
            }
            var arguments = Require(member, symbol, resource, key);
            return Api + "StructureResourceKey.GetString(" + arguments + ", culture)";
        }

        private void ValidateTranslation(ISymbol symbol, INamedTypeSymbol type, string key, bool separator)
        {
            if (Files.Validate(type, key, separator, output.CancellationToken) is { } issue)
                Error(InvalidContract, symbol, $"{symbol} の翻訳を確認してください。{issue}");
        }

        private string Require(Member member, ISymbol symbol, INamedTypeSymbol type, string key)
        {
            ValidateTranslation(symbol, type, key, separator: false);
            string arguments = "typeof(" + TypeName(type) + "), " + Literal(key);
            (member.Resources ??= new()).Add("new " + Api + "StructureResourceKey(" + arguments + ")");
            return arguments;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace Immutive.StructuralView.Generator;

public sealed partial class StructureSchemaGenerator
{
    private static void RegisterDisplaySources(IncrementalGeneratorInitializationContext context,
        IncrementalValuesProvider<GeneratorAttributeSyntaxContext> targets)
    {
        var resources = context.AdditionalTextsProvider.Where(static file =>
            file.Path.EndsWith(".resx", StringComparison.OrdinalIgnoreCase)).Collect();
        // キーの自動生成を使う型では別のルートとの衝突も調べる。通常のモデルは個別の増分生成を維持する。
        context.RegisterSourceOutput(targets.Where(static t => !HasDefaults(t)).Combine(resources),
            static (output, pair) => Generate(output, pair.Left, new(pair.Right)));
        context.RegisterSourceOutput(targets.Where(static t => HasDefaults(t)).Collect().Combine(resources),
            static (output, pair) =>
            {
                var files = new DisplayFiles(pair.Right);
                foreach (var target in pair.Left) Generate(output, target, files);
            });

        static bool HasDefaults(GeneratorAttributeSyntaxContext target)
            => Attribute(target.TargetSymbol, "StructuralResource") is not null ||
                Attribute(target.TargetSymbol.ContainingAssembly, "StructuralResource") is not null ||
                Attribute(target.TargetSymbol, "StructureDisplayResource") is not null ||
                Attribute(target.TargetSymbol.ContainingAssembly, "StructureDisplayResource") is not null;
    }

    // AdditionalFiles の中立リソースだけを静的に検査する。配布する各言語は実際のファイルから別途検査する。
    private sealed class DisplayFiles(ImmutableArray<AdditionalText> resources)
    {
        internal Dictionary<(string Resource, string Key), ISymbol> AutomaticKeys { get; } = new();
        private readonly Dictionary<string, Dictionary<string, string>> loaded = new(StringComparer.OrdinalIgnoreCase);

        internal string? Validate(INamedTypeSymbol resource, string key, bool separator, CancellationToken token)
        {
            if (resources.IsEmpty) return null;
            var fileName = resource.Name + ".resx";
            var candidates = resources.Where(file => StringComparer.OrdinalIgnoreCase.Equals(
                Path.GetFileName(file.Path), fileName)).ToArray();
            if (candidates.Length == 0) return null;
            if (candidates.Length > 1)
                return $"リソース {resource} に対する中立ファイルが複数あります。{string.Join(", ", candidates.Select(c => c.Path))}";

            var file = candidates[0];
            if (!loaded.TryGetValue(fileName, out var values))
            {
                values = new(StringComparer.Ordinal);
                var text = file.GetText(token);
                if (text is null) return $"ファイル {file.Path} を読み取れません。";
                try
                {
                    using var reader = XmlReader.Create(new StringReader(text.ToString()),
                        new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                    var root = XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root;
                    if (root?.Name != "root") return $"ファイル {file.Path} に root 要素がありません。";
                    foreach (var item in root.Elements("data"))
                    {
                        token.ThrowIfCancellationRequested();
                        var name = (string?)item.Attribute("name");
                        if (string.IsNullOrWhiteSpace(name) || item.Element("value") is not { } value)
                            return $"ファイル {file.Path} の data 要素に name と value が必要です。";
                        if (values.ContainsKey(name!)) return $"ファイル {file.Path} 内でキー '{name}' が重複しています。";
                        values.Add(name!, value.Value);
                    }
                }
                catch (XmlException ex) { return $"ファイル {file.Path} を解析できません。{ex.Message}"; }
                loaded.Add(fileName, values);
            }
            return !values.TryGetValue(key, out var translation) || !separator && string.IsNullOrWhiteSpace(translation)
                ? $"リソース {resource} の {file.Path} に翻訳キー '{key}' の文言を追加してください。" : null;
        }
    }
}

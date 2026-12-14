using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Immutive.StructuralView.Generator;

// #9 の比較用。型ごとに作る定義と、親を選んだ後の経路を分ける。
public sealed partial class StructureViewGenerator
{
    private const string Api = "global::Immutive.StructuralView.";

    private static void EmitPaths(StringBuilder b, string id, Node root, IReadOnlyList<Node> nodes)
    {
        var model = TypeName(root.Type);
        bool conflict = root.Type.TypeKind == TypeKind.Interface && root.Type.AllInterfaces.Any(
            type => type.GetMembers("StructureView").Length > 0 || type.GetMembers("Fields").Length > 0);
        for (var type = root.Type; type is not null; type = type.BaseType)
            conflict |= type.GetMembers("StructureView").Length > 0 || type.GetMembers("Fields").Length > 0;
        if (!conflict) b.AppendLine($"    extension({model}) {{");
        Property($"{Api}StructureView<{model}>", conflict ? "View" : "StructureView", "node0.Value.View", true);
        Property(PathName(root, "Root"), "Fields", "default", true);
        if (!conflict) b.AppendLine("    }");
        foreach (var node in nodes)
        {
            var source = TypeName(node.Type);
            var i = node.Index;
            var name = Literal(node == root ? id : id + "::" + node.Type.ToDisplayString());
            b.AppendLine($"    private sealed class Node{i} {{")
                .AppendLine($"        internal {Api}StructureView<{source}> View {{ get; }}");
            for (int j = 0; j < node.Members.Count; j++)
                b.AppendLine($"        internal {Handle(node.Members[j], source)} M{j} = null!;");
            b.AppendLine($"        internal Node{i}() {{")
                .AppendLine($"            View = {Api}StructureView.Define<{source}>({name}, builder => {{");
            for (int j = 0; j < node.Members.Count; j++)
            {
                b.Append($"                M{j} = builder.");
                AppendMember(b, node, node.Members[j], true);
            }
            b.AppendLine("            });\n        }\n    }");
        }

        var members = nodes.SelectMany(n => n.Members).ToArray();
        Path(root, "Root", null);
        foreach (var node in nodes)
        {
            var value = TypeName(node.Type);
            if (members.Any(m => m.Child == node && m.Kind == Kind.Group))
                Path(node, "Group", $"{Api}StructureGroup<{model}, {value}>");
            if (!members.Any(m => m.Child == node && m.Kind == Kind.Repeat)) continue;
            Path(node, "Row", $"{Api}StructureElementSelection<{model}, {value}>");
            var rows = PathName(node, "Rows");
            var row = PathName(node, "Row");
            var raw = $"{Api}StructureRepeat<{model}, {value}>";
            b.AppendLine("    /// <summary>繰り返しと要素の範囲指定です。</summary>")
                .AppendLine($"    public readonly struct {rows} {{")
                .AppendLine($"        internal {rows}({raw} source) => Source = source;")
                .AppendLine("        /// <summary>元の一覧定義です。</summary>")
                .AppendLine($"        public {raw} Source {{ get => field ?? throw new global::System.InvalidOperationException(); private init; }}");
            Method($"{row} All() => new(Source.All())");
            if (node.Key is {} key) Method($"{row} ByKey({TypeName(MemberType(key))} key) => new(Source.ByKey(key))");
            else Method($"{row} ByIndex(int index) => new(Source.ByIndex(index))");
            var field = $"{Api}StructureField<{value}, TValue> field";
            Method($"{row} Where<TValue>({field}, global::System.Func<TValue, bool> test) => new(Source.Where(field, test))");
            Method($"{row} WhereDisplayValue<TValue>({field}, {Api}StructureStyle style, global::System.Func<string, bool> test) => new(Source.WhereDisplayValue(field, style, test))");
            for (int j = 0; j < node.Members.Count; j++)
            {
                var member = node.Members[j];
                // 自己参照の未選択の項目をルートの選択として渡させない。
                if (member.Kind != Kind.Scalar || node == root ||
                    member.Symbol.Name is "ByIndex" or "All" or "ByKey" or "Where" or "WhereDisplayValue" or "Source") continue;
                Property(Handle(member, value), member.Symbol.Name, Field(node, j));
            }
            b.AppendLine("    }");
        }

        string Field(Node node, int index)
        {
            var storage = $"node{node.Index}";
            if (node.Members.Any(m => m.Symbol.Name == storage))
            {
                var ns = root.Type.ContainingNamespace;
                var prefix = ns.IsGlobalNamespace ? "" : ns.ToDisplayString() + ".";
                storage = $"global::{prefix}@{root.Type.Name}Structure.{storage}";
            }
            return $"{storage}.Value.M{index}";
        }

        void Path(Node node, string role, string? handle)
        {
            var name = PathName(node, role);
            var source = "Source";
            while (node.Members.Any(m => m.Symbol.Name == source)) source += "_";
            b.AppendLine("    /// <summary>この位置で選べる項目です。</summary>")
                .AppendLine($"    public readonly struct {name} {{");
            if (handle != null)
                b.AppendLine($"        internal {name}({handle} value) => {source} = value;")
                    .AppendLine("        /// <summary>元の指定です。</summary>")
                    .AppendLine($"        public {handle} {source} {{ get => field ?? throw new global::System.InvalidOperationException(); private init; }}");
            for (int j = 0; j < node.Members.Count; j++)
            {
                var member = node.Members[j];
                var read = Field(node, j);
                var target = member.Symbol.Name;
                if (member.Kind == Kind.Scalar)
                {
                    if (handle is null) Property(Handle(member, model), target, read);
                    else Property($"{Api}StructureSelection<{model}>", target, $"{source}.Get({read})");
                }
                else
                {
                    var group = member.Kind == Kind.Group;
                    var method = !group ? "Repeat" : role == "Row" ? "Group" : "GroupOf";
                    var next = handle is null ? read : $"{source}.{method}({read})";
                    Property(PathName(member.Child!, group ? "Group" : "Rows"), target, $"new({next})");
                }
            }
            b.AppendLine("    }");
        }
        void Property(string type, string name, string body, bool shared = false)
            => b.AppendLine("        /// <summary>型付きの定義または選択です。</summary>")
                .AppendLine($"        public {(shared ? "static " : "")}{type} @{name} => {body};");
        void Method(string code) => b.AppendLine("        /// <summary>要素の範囲を指定します。</summary>")
            .AppendLine($"        public {code};");
    }

    private static string PathName(Node node, string role)
    {
        var name = role + node.Index;
        while (node.Members.Any(m => m.Symbol.Name == name)) name += "_";
        return name;
    }

    private static string Handle(Member member, string source)
    {
        var type = member.Kind == Kind.Scalar ? "StructureField" : member.Kind == Kind.Group ? "StructureGroup" : "StructureRepeat";
        var value = member.Kind == Kind.Scalar ? TypeName(member.Type) : TypeName(member.Child!.Type);
        return $"{Api}{type}<{source}, {value}>";
    }
}

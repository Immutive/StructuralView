using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Immutive.StructuralView.Generator;

public sealed partial class StructureSchemaGenerator
{
    private const string Api = "global::Immutive.StructuralView.";

    private enum PathRole { Root, Group, Sequence, Dictionary, Element }

    private static void EmitPaths(StringBuilder b, string id, Node root, IReadOnlyList<Node> nodes)
    {
        var model = TypeName(root.Type);
        // A real member hides the extension. Keep the two entry points together in that case.
        bool conflict = root.Type.Name is "StructureSchema" or "StructureFields" ||
            root.Type.TypeKind == TypeKind.Interface && root.Type.AllInterfaces.Any(HasEntryPoint);
        for (var type = root.Type; type is not null; type = type.BaseType)
            conflict |= HasEntryPoint(type);
        if (!conflict) b.AppendLine($"    extension({model}) {{");
        Property($"{Api}StructureSchema<{model}>", conflict ? "Schema" : "StructureSchema", "node0.Value.Schema",
            "入力を読み取り、比較するための共通のスキーマです。");
        Property(PathName(root, PathRole.Root), "StructureFields", "default", "生成したスキーマの項目を型付きで指定します。");
        if (!conflict) b.AppendLine("    }");
        foreach (var node in nodes)
        {
            var source = TypeName(node.Type);
            var i = node.Index;
            var name = Literal(node == root ? id : id + "::" + node.Type.ToDisplayString());
            b.AppendLine($"    private sealed class Node{i} {{")
                .AppendLine($"        internal {Api}StructureSchema<{source}> Schema {{ get; }}");
            for (int j = 0; j < node.Members.Count; j++)
                b.AppendLine($"        internal {Handle(node.Members[j], source)} M{j} = null!;");
            b.AppendLine($"        internal Node{i}() {{")
                .AppendLine($"            Schema = {Api}StructureSchema.Define<{source}>({name}, builder => {{");
            for (int j = 0; j < node.Members.Count; j++)
            {
                b.Append($"                M{j} = builder.");
                AppendMember(b, node, node.Members[j]);
            }
            b.AppendLine("            });\n        }\n    }");
        }

        // Each role is generated once per type, even for shared or recursive subtrees.
        var groups = new HashSet<Node>();
        var repeats = new HashSet<Node>();
        var maps = new HashSet<Node>();
        var storage = new string[nodes.Count];
        foreach (var node in nodes)
        {
            var field = $"node{node.Index}";
            foreach (var member in node.Members)
            {
                if (member.Kind == Kind.Group) groups.Add(member.Child!);
                if (member.Kind == Kind.Repeat) repeats.Add(member.Child!);
                if (member.Kind == Kind.Dictionary) maps.Add(member.Child!);
                if (member.Symbol.Name != field) continue;
                var ns = root.Type.ContainingNamespace;
                var prefix = ns.IsGlobalNamespace ? "" : ns.ToDisplayString() + ".";
                field = $"global::{prefix}@{root.Type.Name}Structure.{field}";
            }
            storage[node.Index] = field;
        }
        if (nodes.Any(n => n.Members.Any(m => m.Kind == Kind.Values))) Values(keyed: false);
        if (nodes.Any(n => n.Members.Any(m => m.Kind is Kind.DictionaryValues or Kind.SetValues))) Values(keyed: true);
        void Values(bool keyed)
        {
            // Share one typed path across all scalar element types and placements.
            var raw = $"{Api}StructureRepeat<{model}, TValue>";
            var selection = $"{Api}StructureSelection<{model}>";
            var name = keyed ? "KeyedValues" : "Values";
            var parameters = keyed ? "TKey, TValue" : "TValue";
            b.AppendLine(keyed ? "    /// <summary>辞書や集合から単一値を選びます。</summary>" :
                "    /// <summary>配列やリストから単一値を選びます。</summary>")
                .AppendLine($"    public readonly struct {name}<{parameters}> {{");
            AppendSource(b, root, name, raw, "Source");
            b.AppendLine($"        private {Api}StructureField<TValue, TValue> Item => Source.Element.GetField<TValue>();");
            Method($"{selection} All() => Source.All().Get(Item)");
            if (keyed) Method($"{selection} ByKey(TKey key) => Source.ByKey(key).Get(Item)");
            else Method($"{selection} ByIndex(int index) => Source.ByIndex(index).Get(Item)");
            Method($"{selection} Where(global::System.Func<TValue, bool> test)",
                "var item = Item; return Source.Where(item, test).Get(item);");
            Method($"{selection} WhereDisplayValue({Api}StructureStyle style, global::System.Func<string, bool> test)",
                "var item = Item; return Source.WhereDisplayValue(item, style, test).Get(item);");
            b.AppendLine("    }");
        }
        Path(root, PathRole.Root, null);
        foreach (var node in nodes)
        {
            var value = TypeName(node.Type);
            if (groups.Contains(node))
            {
                Path(node, PathRole.Group, $"{Api}StructureGroup<{model}, {value}>");
                AddedField(node, value, PathRole.Group);
            }
            if (!repeats.Contains(node) && !maps.Contains(node)) continue;
            Path(node, PathRole.Element, $"{Api}StructureElementSelection<{model}, {value}>");
            AddedField(node, value, PathRole.Element);
            if (repeats.Contains(node)) Repeat(node, value, PathRole.Sequence);
            if (maps.Contains(node))
            {
                Repeat(node, value, PathRole.Dictionary);
                // 値に Get プロパティがあっても、項目選択と Get(field) の両方を使えるようにする。
                b.AppendLine("    /// <summary>選択した要素から指定の値を取得します。</summary>")
                    .AppendLine($"    public static {Api}StructureSelection<{model}> Get<TValue>(this {PathName(node, PathRole.Element)} element,")
                    .AppendLine($"        {Api}StructureField<{value}, TValue> field) => element.{AvailableName(node, "Source")}.Get(field);");
            }
        }

        void AddedField(Node node, string value, PathRole role)
        {
            b.AppendLine("    /// <summary>この位置に一括追加した値を選びます。</summary>")
                .AppendLine($"    public static {Api}StructureSelection<{model}> Get<TValue>(this {PathName(node, role)} placement,")
                .AppendLine($"        {Api}StructureAddedField<{value}, TValue> field) => placement.{AvailableName(node, "Source")}.Get(field);");
        }

        void Repeat(Node node, string value, PathRole role)
        {
            // 辞書のキーは値側の StructureSchemaKey と独立し、同じ値型でも配置ごとに異なり得る。
            var repeat = PathName(node, role);
            var keyType = role == PathRole.Dictionary ? AvailableName(node, "TKey") : null;
            var element = PathName(node, PathRole.Element);
            var raw = $"{Api}StructureRepeat<{model}, {value}>";
            b.AppendLine("    /// <summary>繰り返しと要素の範囲指定です。</summary>")
                .AppendLine($"    public readonly struct {repeat}{(keyType is null ? "" : $"<{keyType}>")} {{");
            AppendSource(b, node, repeat, raw, "Source");
            Method($"{element} All() => new(Source.All())");
            if (keyType is not null) Method($"{element} ByKey({keyType} key) => new(Source.ByKey(key))");
            else if (node.Key is {} key) Method($"{element} ByKey({TypeName(MemberType(key))} key) => new(Source.ByKey(key))");
            else Method($"{element} ByIndex(int index) => new(Source.ByIndex(index))");
            var field = $"{Api}StructureField<{value}, TValue> field";
            Method($"{element} Where<TValue>({field}, global::System.Func<TValue, bool> test) => new(Source.Where(field, test))");
            Method($"{element} WhereDisplayValue<TValue>({field}, {Api}StructureStyle style, global::System.Func<string, bool> test) => new(Source.WhereDisplayValue(field, style, test))");
            for (int j = 0; j < node.Members.Count; j++)
            {
                var member = node.Members[j];
                // 自己参照の未選択の項目をルートの選択として渡させない。
                if ((member.Kind != Kind.Scalar && member.ValueElement is null) || node == root ||
                    member.Symbol.Name is "ByIndex" or "All" or "ByKey" or "Where" or "WhereDisplayValue" or "Source" or "get_Source") continue;
                Property(Handle(member, value), PropertyName(node, member), Field(node, j));
            }
            b.AppendLine("    }");
        }

        // The generated path is a struct. An implicit conversion to the underlying
        // handle would not let C# infer the element type in an untyped lambda.
        // Emit a single forwarder per direct child type and role, not per property.
        foreach (var node in nodes)
        {
            if (node == root) continue;
            if (root.Members.Any(m => m.Child == node && m.Kind == Kind.Group))
                Transform(node, PathRole.Group);
            if (root.Members.Any(m => m.Child == node && m.Kind == Kind.Repeat))
                Transform(node, PathRole.Sequence);
            if (root.Members.Any(m => m.Child == node && m.Kind == Kind.Dictionary))
                Transform(node, PathRole.Dictionary);
        }

        void Transform(Node node, PathRole role)
        {
            var source = role == PathRole.Group ? AvailableName(node, "Source") : "Source";
            var generic = role == PathRole.Dictionary ? "<TKey>" : "";
            var parent = $"{Api}StructureSchema<{model}>";
            var child = $"{Api}StructureSchema<{TypeName(node.Type)}>";
            b.AppendLine("    /// <summary>指定した位置だけで子のスキーマを変換します。</summary>")
                .AppendLine($"    public static {parent} Transform{generic}(this {parent} schema, {PathName(node, role)}{generic} target,")
                .AppendLine($"        global::System.Func<{child}, {child}> transform) => schema.Transform(target.{source}, transform);");
        }

        string Field(Node node, int index) => $"{storage[node.Index]}.Value.M{index}";

        void Path(Node node, PathRole role, string? handle)
        {
            var name = PathName(node, role);
            var source = AvailableName(node, "Source");
            b.AppendLine("    /// <summary>この位置で選べる項目です。</summary>")
                .AppendLine($"    public readonly struct {name} {{");
            if (handle is not null) AppendSource(b, node, name, handle, source);
            for (int j = 0; j < node.Members.Count; j++)
            {
                var member = node.Members[j];
                var read = Field(node, j);
                var target = PropertyName(node, member);
                if (member.Kind == Kind.Scalar)
                {
                    if (handle is null) Property(Handle(member, model), target, read);
                    else Property($"{Api}StructureSelection<{model}>", target, $"{source}.Get({read})");
                }
                else
                {
                    var group = member.Kind == Kind.Group;
                    var method = !group ? "Repeat" : role == PathRole.Element ? "Group" : "GroupOf";
                    var next = handle is null ? read : $"{source}.{method}({read})";
                    var path = member.Kind switch
                    {
                        Kind.Values => $"Values<{TypeName(member.ValueElement!)}>",
                        Kind.DictionaryValues or Kind.SetValues => $"KeyedValues<{TypeName(member.KeyType!)}, {TypeName(member.ValueElement!)}>",
                        Kind.Dictionary => $"{PathName(member.Child!, PathRole.Dictionary)}<{TypeName(member.KeyType!)}>",
                        _ => PathName(member.Child!, group ? PathRole.Group : PathRole.Sequence)
                    };
                    Property(path, target, $"new({next})");
                }
            }
            b.AppendLine("    }");
        }
        void Property(string type, string name, string body, string? entry = null)
        {
            var modifier = entry is not null ? "static " : name is
                "ToString" or "GetType" or "GetHashCode" or "Equals" or "ReferenceEquals" or "MemberwiseClone"
                ? "new " : "";
            b.AppendLine($"        /// <summary>{entry ?? "型付きの定義または選択です。"}</summary>")
                .AppendLine($"        public {modifier}{type} @{name} => {body};");
        }
        void Method(string code, string? body = null)
            => b.AppendLine("        /// <summary>要素の範囲を指定します。</summary>")
                .AppendLine(body is null ? $"        public {code};" : $"        public {code} {{ {body} }}");
    }

    private static bool HasEntryPoint(INamedTypeSymbol type)
        => type.GetMembers("StructureSchema").Length != 0 || type.GetMembers("StructureFields").Length != 0;

    private static void AppendSource(StringBuilder b, Node node, string name, string handle, string property)
    {
        // A member named "field" would collide with the C# 14 backing-field keyword.
        var storage = AvailableName(node, "_source");
        b.AppendLine($"        private readonly {handle}? {storage};")
            .AppendLine($"        internal {name}({handle} value) => {storage} = value;")
            .AppendLine("        /// <summary>拡張や選択に使う元の指定です。</summary>")
            .AppendLine($"        public {handle} {property} => {storage} ?? throw new global::System.InvalidOperationException();");
    }

    private static string PropertyName(Node node, Member member)
    {
        // Two public fields Count and get_Count are legal. Two properties with
        // those names would share the same metadata name as the first getter.
        var name = member.Symbol.Name;
        if (!name.StartsWith("get_", System.StringComparison.Ordinal)) return name;
        var property = name.Substring(4);
        return node.Members.Any(m => m.Symbol.Name == property) ? AvailableName(node, "_" + name) : name;
    }

    private static string PathName(Node node, PathRole role)
    {
        var prefix = role switch
        {
            PathRole.Root => "Root",
            PathRole.Group => "Group",
            PathRole.Sequence => "Repeat",
            PathRole.Dictionary => "Map",
            PathRole.Element => "Element",
            _ => throw new System.ArgumentOutOfRangeException(nameof(role))
        };
        return AvailableName(node, prefix + node.Index);
    }

    private static string AvailableName(Node node, string name)
    {
        while (node.Members.Any(m => m.Symbol.Name == name || m.Symbol.Name == "get_" + name)) name += "_";
        return name;
    }

    private static string Handle(Member member, string source)
    {
        var type = member.Kind == Kind.Scalar ? "StructureField" : member.Kind == Kind.Group ? "StructureGroup" : "StructureRepeat";
        var value = TypeName(member.Kind == Kind.Scalar ? member.Type : member.ValueElement ?? member.Child!.Type);
        return $"{Api}{type}<{source}, {value}>";
    }
}

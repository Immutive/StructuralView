using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Immutive.StructuralView.Generator;

public sealed partial class StructureSchemaGenerator
{
    private const string Api = "global::Immutive.StructuralView.";

    private enum PathRole { Root, Group, Sequence, Dictionary, Element, Cells }

    private static void EmitPaths(StringBuilder b, string id, Node root, IReadOnlyList<Node> nodes, string companion)
    {
        var model = TypeName(root.Type);
        var recursive = nodes.Any(n => n.NeedsDeclaration);
        bool conflict = EntryPointConflict(root.Type);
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
            b.AppendLine($"    private sealed class Node{i} {{");
            if (recursive)
                b.AppendLine($"        internal {Api}StructureDeclaration<{source}> Declaration {{ get; }}")
                    .AppendLine($"        internal {Api}StructureSchema<{source}> Schema => Declaration.Schema;")
                    .AppendLine($"        internal Node{i} Ready {{ get {{ _ = Schema; return this; }} }}");
            else b.AppendLine($"        internal {Api}StructureSchema<{source}> Schema {{ get; }}");
            for (int j = 0; j < node.Members.Count; j++)
            {
                var member = node.Members[j];
                b.AppendLine($"        internal {Handle(member, source)} M{j} = null!;");
                if (member.Nested is { } nested)
                    for (int depth = 0; depth < nested.Count - 1; depth++)
                        b.AppendLine($"        internal {Api}StructureRepeat<{TypeName(nested[depth])}, {TypeName(nested[depth + 1])}> B{j}_{depth} = null!;");
                if (member.FlagElement is { } flags)
                    b.AppendLine($"        internal {Api}StructureRepeat<{TypeName(member.ValueElement!)}, {TypeName(flags)}> B{j} = null!;");
            }
            b.AppendLine($"        internal Node{i}() {{")
                .AppendLine(recursive ? $"            Declaration = new({name}, builder => {{" :
                    $"            Schema = {Api}StructureSchema.Define<{source}>({name}, builder => {{");
            for (int j = 0; j < node.Members.Count; j++)
            {
                b.Append($"                M{j} = builder.");
                AppendMember(b, node, node.Members[j], j, recursive);
            }
            b.AppendLine("            });\n        }\n    }");
        }

        // Each role is generated once per type, even for shared or recursive subtrees.
        var groups = new HashSet<Node>();
        var repeats = new HashSet<Node>();
        var maps = new HashSet<Node>();
        var grids = new HashSet<Node>();
        var ns = root.Type.ContainingNamespace;
        var owner = $"global::{(ns.IsGlobalNamespace ? "" : ns.ToDisplayString() + ".")}@{companion}";
        var storage = new string[nodes.Count];
        foreach (var node in nodes)
        {
            var field = $"node{node.Index}";
            foreach (var member in node.Members)
            {
                if (member.Kind == Kind.Group) groups.Add(member.Child!);
                if (member.Kind == Kind.Repeat) repeats.Add(member.Child!);
                if (member.Nested is not null && member.Child is not null) repeats.Add(member.Child);
                if (member.Kind == Kind.Dictionary) maps.Add(member.Child!);
                if (member.Kind == Kind.Grid) grids.Add(member.Child!);
                if (member.Symbol.Name != field) continue;
                field = $"{owner}.{field}";
            }
            storage[node.Index] = field;
        }
        var flagCollections = nodes.SelectMany(n => n.Members).Where(m => m.FlagElement is not null)
            .Select(m => m.Kind).Distinct().ToArray();
        foreach (var kind in flagCollections) FlagValues(kind);
        if (nodes.Any(n => n.Members.Any(m => m.Kind == Kind.Values && m.FlagElement is null ||
            m.Nested is not null && m.Child is null))) Values(keyed: false);
        if (nodes.Any(n => n.Members.Any(m => m.Kind == Kind.KeyedSequence))) Values(keyed: true, sequence: true);
        if (flagCollections.Length != 0 || nodes.Any(n => n.Members.Any(m => m.Kind is Kind.DictionaryValues or Kind.SetValues or Kind.Flags)))
            Values(keyed: true);
        var scalarGrids = nodes.Any(n => n.Members.Any(m => m.Kind == Kind.GridValues));
        if (scalarGrids || grids.Count != 0)
        {
            b.AppendLine("    /// <summary>矩形配列の範囲と座標を指定します。</summary>")
                .AppendLine("    public readonly struct Grid<TCells> {")
                .AppendLine($"        internal Grid({Api}StructureSelection<{model}> shape, TCells cells) => (Shape, Cells) = (shape, cells);")
                .AppendLine("        /// <summary>各次元の下限と長さを選びます。</summary>")
                .AppendLine($"        public {Api}StructureSelection<{model}> Shape {{ get; }}")
                .AppendLine("        /// <summary>配列の要素を選びます。</summary>")
                .AppendLine("        public TCells Cells { get; }")
                .AppendLine("    }");
            if (scalarGrids)
            {
                Values(keyed: false, grid: true);
                b.AppendLine($"    private static Grid<CellValues<TValue>> GridOf<TValue>({Api}StructureGrid<{model}, TValue> grid) => new(grid.Shape, new(grid.Cells));");
            }
        }
        void FlagValues(Kind kind)
        {
            var map = kind == Kind.DictionaryValues;
            var name = FlagName(kind);
            var parameters = map ? "TKey, TValue, TEnum" : "TValue, TEnum";
            var source = $"{Api}StructureRepeat<{model}, TValue>";
            var bits = $"{Api}StructureRepeat<TValue, TEnum>";
            var inner = "KeyedValues<TEnum, TEnum>";
            b.AppendLine("    /// <summary>要素を指定してから、そのビット集合を選びます。</summary>")
                .AppendLine($"    public readonly struct {name}<{parameters}> {{")
                .AppendLine($"        private readonly {bits} _bits;")
                .AppendLine($"        internal {name}({source} source, {bits} bits) => (Source, _bits) = (source, bits);")
                .AppendLine("        /// <summary>ビット集合を要素として持つ繰り返しです。</summary>")
                .AppendLine($"        public {source} Source {{ get; }}");
            Method($"{inner} All() => new(Source.All().Repeat(_bits))");
            if (kind == Kind.Values) Method($"{inner} ByIndex(int index) => new(Source.ByIndex(index).Repeat(_bits))");
            else if (kind == Kind.GridValues)
            {
                Method($"{inner} ByCoordinate(params int[] indices) => new(Source.ByCoordinate(indices).Repeat(_bits))");
                Method($"{Api}StructureSelection<{model}> AllKeys() => Source.AllKeys()");
            }
            else
            {
                Method($"{inner} ByKey({(map ? "TKey" : "TValue")} key) => new(Source.ByKey(key).Repeat(_bits))");
                if (map)
                {
                    Method($"{Api}StructureSelection<{model}> AllKeys() => Source.AllKeys()");
                    Method($"{Api}StructureSelection<{model}> Key(TKey key) => Source.Key(key)");
                }
            }
            b.AppendLine("    }");
            if (kind == Kind.GridValues)
                b.AppendLine($"    private static Grid<{name}<TValue, TEnum>> GridOf<TValue, TEnum>({Api}StructureGrid<{model}, TValue> grid, {bits} bits) => new(grid.Shape, new(grid.Cells, bits));");
        }

        void Values(bool keyed, bool grid = false, bool sequence = false)
        {
            // Share one typed path across all scalar element types and placements.
            var raw = $"{Api}StructureRepeat<{model}, TValue>";
            var selection = $"{Api}StructureSelection<{model}>";
            var name = grid ? "CellValues" : sequence ? "KeyedSequence" : keyed ? "KeyedValues" : "Values";
            var parameters = keyed ? "TKey, TValue" : "TValue";
            b.AppendLine(keyed && !sequence ? "    /// <summary>辞書や集合から単一値を選びます。</summary>" :
                "    /// <summary>配列やリストから単一値を選びます。</summary>")
                .AppendLine($"    public readonly struct {name}<{parameters}> {{");
            AppendSource(b, root, name, raw, "Source");
            b.AppendLine($"        private {Api}StructureField<TValue, TValue> Item => Source.Element.GetField<TValue>();");
            Method($"{selection} All() => Source.All().Get(Item)");
            if (keyed)
            {
                Method($"{selection} ByKey(TKey key) => Source.ByKey(key).Get(Item)");
                if (!sequence)
                {
                    Method($"{selection} AllKeys() => Source.AllKeys()");
                    Method($"{selection} Key(TKey key) => Source.Key(key)");
                }
            }
            else if (grid)
            {
                Method($"{selection} ByCoordinate(params int[] indices) => Source.ByCoordinate(indices).Get(Item)");
                Method($"{selection} AllKeys() => Source.AllKeys()");
            }
            else Method($"{selection} ByIndex(int index) => Source.ByIndex(index).Get(Item)");
            Method($"{selection} Where(global::System.Func<TValue, bool> test)",
                "var item = Item; return Source.Where(item, test).Get(item);");
            Method($"{selection} WhereDisplayValue({Api}StructureStyle style, global::System.Func<string, bool> test)",
                "var item = Item; return Source.WhereDisplayValue(item, style, test).Get(item);");
            b.AppendLine("    }");
        }
        foreach (var node in nodes)
            for (int j = 0; j < node.Members.Count; j++)
                if (node.Members[j].Nested is not null)
                    EmitSequences(b, model, node, j, storage[node.Index] + ".Value" + (recursive ? ".Ready" : ""));

        EmitConditions(b, root, nodes, repeats.Concat(maps).Concat(grids).Distinct().ToArray(),
            (type, name, body) => Property(type, name, body));
        Path(root, PathRole.Root, null);
        foreach (var node in nodes)
        {
            var value = TypeName(node.Type);
            if (groups.Contains(node))
            {
                Path(node, PathRole.Group, $"{Api}StructureGroup<{model}, {value}>");
                AddedField(node, value, PathRole.Group);
            }
            if (!repeats.Contains(node) && !maps.Contains(node) && !grids.Contains(node)) continue;
            // 同じ定義、同じ配置の条件項目を呼び出しごとに作り直さない。
            // 未使用の配置には、入力や条件用のオブジェクトを確保しない。
            if (node != root && node.Members.Any(m => m.Kind == Kind.Scalar))
            {
                b.AppendLine($"    private static class Conditions{node.Index}<TScope> {{");
                for (int j = 0; j < node.Members.Count; j++)
                {
                    var member = node.Members[j];
                    if (member.Kind != Kind.Scalar) continue;
                    var type = Condition(false, value, TypeName(member.Type), "TScope");
                    b.AppendLine($"        internal static readonly {type} M{j} = new({Field(node, j)});");
                }
                b.AppendLine("    }");
            }
            Path(node, PathRole.Element, $"{Api}StructureElementSelection<{model}, {value}>");
            AddedField(node, value, PathRole.Element);
            if (repeats.Contains(node)) Repeat(node, value, PathRole.Sequence);
            if (grids.Contains(node))
            {
                Repeat(node, value, PathRole.Cells);
                b.AppendLine($"    private static Grid<{PathName(node, PathRole.Cells)}<TScope>> GridOf{node.Index}<TScope>({Api}StructureGrid<{model}, {value}> grid) => new(grid.Shape, new(grid.Cells));");
            }
            if (maps.Contains(node))
            {
                Repeat(node, value, PathRole.Dictionary);
                // 値の型に Key や AllKeys があっても、辞書のキーを指定できるようにする。
                var map = PathName(node, PathRole.Dictionary);
                b.AppendLine("    /// <summary>辞書のキーだけをすべて選びます。</summary>")
                    .AppendLine($"    public static {Api}StructureSelection<{model}> AllKeys<TKey, TScope>(this {map}<TKey, TScope> map) => map.Source.AllKeys();")
                    .AppendLine("    /// <summary>指定したキーに対応する辞書のキーを選びます。</summary>")
                    .AppendLine($"    public static {Api}StructureSelection<{model}> Key<TKey, TScope>(this {map}<TKey, TScope> map, TKey key) => map.Source.Key(key);");
                // 値に Get プロパティがあっても、項目選択と Get(field) の両方を使えるようにする。
                b.AppendLine("    /// <summary>選択した要素から指定の値を取得します。</summary>")
                    .AppendLine($"    public static {Api}StructureSelection<{model}> Get<TValue, TScope>(this {PathName(node, PathRole.Element)}<TScope> element,")
                    .AppendLine($"        {Api}StructureField<{value}, TValue> field) => element.{AvailableName(node, "Source")}.Get(field);");
            }
        }

        void AddedField(Node node, string value, PathRole role)
        {
            b.AppendLine("    /// <summary>この位置に追加した値を選びます。</summary>")
                .AppendLine($"    public static {Api}StructureSelection<{model}> Get<TScope>(this {PathName(node, role)}<TScope> placement,")
                .AppendLine($"        {Api}StructureAddedField<{value}> field) => placement.{AvailableName(node, "Source")}.Get(field);");
        }

        void Repeat(Node node, string value, PathRole role)
        {
            // 辞書のキーは値側の StructureSchemaKey と独立し、同じ値型でも配置ごとに異なり得る。
            var repeat = PathName(node, role);
            var keyType = role == PathRole.Dictionary ? AvailableName(node, "TKey") : null;
            var scope = AvailableName(node, "TScope");
            var element = $"{PathName(node, PathRole.Element)}<{scope}>";
            var raw = $"{Api}StructureRepeat<{model}, {value}>";
            b.AppendLine("    /// <summary>繰り返しと要素の範囲指定です。</summary>")
                .AppendLine($"    public readonly struct {repeat}<{(keyType is null ? "" : keyType + ", ")}{scope}> {{");
            AppendSource(b, node, repeat, raw, "Source");
            Method($"{element} All() => new(Source.All())");
            if (role == PathRole.Cells)
            {
                Method($"{element} ByCoordinate(params int[] indices) => new(Source.ByCoordinate(indices))");
                Method($"{Api}StructureSelection<{model}> AllKeys() => Source.AllKeys()");
            }
            else if (keyType is not null) Method($"{element} ByKey({keyType} key) => new(Source.ByKey(key))");
            else if (node.Key is {} key) Method($"{element} ByKey({TypeName(MemberType(key))} key) => new(Source.ByKey(key))");
            else Method($"{element} ByIndex(int index) => new(Source.ByIndex(index))");
            var field = Condition(node == root, value, "TValue", scope);
            var handle = node == root ? "field.Field" : "field";
            Method($"{element} Where<TValue>({field} field, global::System.Func<TValue, bool> test) => new(Source.Where({handle}, test))");
            Method($"{element} WhereDisplayValue<TValue>({field} field, {Api}StructureStyle style, global::System.Func<string, bool> test) => new(Source.WhereDisplayValue({handle}, style, test))");
            for (int j = 0; j < node.Members.Count; j++)
            {
                var member = node.Members[j];
                if (role == PathRole.Cells && member.Symbol.Name is "ByCoordinate" or "AllKeys" ||
                    member.Symbol.Name is "ByIndex" or "All" or "ByKey" or "Where" or "WhereDisplayValue" or "Source" or "get_Source") continue;
                var target = PropertyName(node, member);
                if (member.Kind == Kind.Scalar)
                    Property(Condition(node == root, value, TypeName(member.Type), scope), target, node == root
                        ? $"new({Field(node, j)})" : $"{owner}.Conditions{node.Index}<{scope}>.M{j}");
                else if (member.Kind == Kind.Group)
                    Property(ConditionGroup(member.Child!, node == root, value, scope), target,
                        $"new(Source.Element, [{Literal(member.Id)}])");
                else if (member.ValueElement is not null && node != root)
                    Property(Handle(member, value), target, Field(node, j));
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
            var generic = role == PathRole.Dictionary ? "<TKey, TScope>" : "<TScope>";
            var parent = $"{Api}StructureSchema<{model}>";
            var child = $"{Api}StructureSchema<{TypeName(node.Type)}>";
            b.AppendLine("    /// <summary>指定した位置だけで子のスキーマを変換します。</summary>")
                .AppendLine($"    public static {parent} Transform{generic}(this {parent} schema, {PathName(node, role)}{generic} target,")
                .AppendLine($"        global::System.Func<{child}, {child}> transform) => schema.Transform(target.{source}, transform);");
        }

        string Field(Node node, int index, string prefix = "M") => $"{storage[node.Index]}.Value.{(recursive ? "Ready." : "")}{prefix}{index}";

        void Path(Node node, PathRole role, string? handle)
        {
            var name = PathName(node, role);
            var source = AvailableName(node, "Source");
            b.AppendLine("    /// <summary>この位置で選べる項目です。</summary>")
                .AppendLine($"    public readonly struct {name}{(handle is null ? "" : $"<{AvailableName(node, "TScope")}>")} {{");
            if (handle is not null) AppendSource(b, node, name, handle, source);
            for (int j = 0; j < node.Members.Count; j++)
            {
                var member = node.Members[j];
                var read = Field(node, j);
                var target = PropertyName(node, member);
                var scope = Scope(node, role, j);
                if (member.Kind == Kind.Scalar)
                {
                    if (handle is null) Property(Handle(member, model), target, read);
                    else Property($"{Api}StructureSelection<{model}>", target, $"{source}.Get({read})");
                }
                else if (member.Nested is not null)
                {
                    var next = handle is null ? read : $"{source}.Repeat({read})";
                    Property(SequencePath(node, j, 0, member.Child is null ? null : scope), target, $"new({next})");
                }
                else if (member.FlagElement is { } flags)
                {
                    var key = member.Kind == Kind.DictionaryValues ? TypeName(member.KeyType!) + ", " : "";
                    var bits = Field(node, j, "B");
                    var collection = $"{FlagName(member.Kind)}<{key}{TypeName(member.ValueElement!)}, {TypeName(flags)}>";
                    if (member.Kind == Kind.GridValues)
                    {
                        var grid = handle is null ? read : $"{read}.In({source})";
                        Property($"Grid<{collection}>", target, $"{owner}.GridOf({grid}, {bits})");
                    }
                    else
                    {
                        var next = handle is null ? read : $"{source}.Repeat({read})";
                        Property(collection, target, $"new({next}, {bits})");
                    }
                }
                else if (member.Kind is Kind.Grid or Kind.GridValues)
                {
                    var cells = member.Child is null ? $"CellValues<{TypeName(member.ValueElement!)}>" :
                        $"{PathName(member.Child, PathRole.Cells)}<{scope}>";
                    var grid = handle is null ? read : $"{read}.In({source})";
                    var method = member.Child is null ? "GridOf" : $"GridOf{member.Child.Index}<{scope}>";
                    Property($"Grid<{cells}>", target, $"{owner}.{method}({grid})");
                }
                else
                {
                    var group = member.Kind == Kind.Group;
                    var method = !group ? "Repeat" : role == PathRole.Element ? "Group" : "GroupOf";
                    var next = handle is null ? read : $"{source}.{method}({read})";
                    var path = member.Kind switch
                    {
                        Kind.Values => $"Values<{TypeName(member.ValueElement!)}>",
                        Kind.KeyedSequence => $"KeyedSequence<{TypeName(member.KeyType!)}, {TypeName(member.ValueElement!)}>",
                        Kind.DictionaryValues or Kind.SetValues or Kind.Flags => $"KeyedValues<{TypeName(member.KeyType!)}, {TypeName(member.ValueElement!)}>",
                        Kind.Dictionary => $"{PathName(member.Child!, PathRole.Dictionary)}<{TypeName(member.KeyType!)}, {scope}>",
                        _ => $"{PathName(member.Child!, group ? PathRole.Group : PathRole.Sequence)}<{scope}>"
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

    private static bool EntryPointConflict(INamedTypeSymbol root)
    {
        // A real member hides the extension. Keep the two entry points together in that case.
        bool conflict = root.Name is "StructureSchema" or "StructureFields" ||
            root.TypeKind == TypeKind.Interface && root.AllInterfaces.Any(HasEntryPoint);
        for (var type = root; type is not null; type = type.BaseType)
            conflict |= HasEntryPoint(type);
        return conflict;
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
            PathRole.Cells => "Cells",
            _ => throw new System.ArgumentOutOfRangeException(nameof(role))
        };
        return AvailableName(node, prefix + node.Index);
    }

    private static string AvailableName(Node node, string name)
    {
        while (node.Members.Any(m => m.Symbol.Name == name || m.Symbol.Name == "get_" + name)) name += "_";
        return name;
    }

    private static string FlagName(Kind kind) => kind switch
    {
        Kind.Values => "FlagValues",
        Kind.GridValues => "FlagCells",
        Kind.DictionaryValues => "FlagMap",
        Kind.SetValues => "FlagSets",
        _ => throw new System.ArgumentOutOfRangeException(nameof(kind))
    };

    private static string Handle(Member member, string source)
    {
        var type = member.Kind switch
        {
            Kind.Scalar => "StructureField",
            Kind.Group => "StructureGroup",
            Kind.Grid or Kind.GridValues => "StructureGrid",
            _ => "StructureRepeat"
        };
        var value = TypeName(member.Kind == Kind.Scalar ? member.Type : member.ValueElement ?? member.Child!.Type);
        return $"{Api}{type}<{source}, {value}>";
    }
}

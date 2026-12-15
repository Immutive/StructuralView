using System;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Immutive.StructuralView.Generator;

public sealed partial class StructureSchemaGenerator
{
    private static bool CanEmitRows(Node node)
        => node.Type.TypeKind == TypeKind.Class && node.Key is null && node.Members.Count is > 0 and <= 32
            && node.Members.All(m => m.Kind == Kind.Scalar && m.Type.TypeKind != TypeKind.Dynamic && m.Id == m.Symbol.Name);

    private static void EmitRows(StringBuilder b, Node node, string source)
    {
        // 定義と同じ ID 順で読む。null が現れた行からは通常の走査で続ける。
        var fields = node.Members.OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();
        const string parameters = "in RowPaths paths, ref TVisitor state";
        const string kind = Api + "StructureGroupKind.Object";
        b.AppendLine($"        protected override int VisitValues<TVisitor>({source}[] rows, {parameters}) {{")
            .AppendLine("            var visitor = state;")
            .AppendLine("            try {")
            .AppendLine("                for (int i = 0; i < rows.Length; i++) {")
            .AppendLine("                    var item = rows[i];")
            .AppendLine("                    if (item is null) return i;")
            .AppendLine("                    var row = paths.Row(i);")
            .AppendLine($"                    if (!visitor.Enter(row, {kind})) return -1;");
        for (int i = 0; i < fields.Length; i++)
            b.AppendLine($"                    if (!visitor.Value(paths.Field(i, {i}), item.@{fields[i].Symbol.Name})) return -1;");
        b.AppendLine($"                    if (!visitor.Leave(row, {kind})) return -1;")
            .AppendLine("                }")
            .AppendLine("                return rows.Length;")
            .AppendLine("            } finally { state = visitor; }")
            .AppendLine("        }")
            .AppendLine($"        protected override int VisitChanges<TVisitor>({source}[] before, {source}[] after, int count, {parameters}) {{")
            .AppendLine("            var visitor = state;")
            .AppendLine("            try {")
            .AppendLine("                for (int i = 0; i < count; i++) {")
            .AppendLine("                    var x = before[i];")
            .AppendLine("                    var y = after[i];")
            .AppendLine("                    if (x is null || y is null) return i;");
        for (int i = 0; i < fields.Length; i++)
        {
            string member = "@" + fields[i].Symbol.Name;
            b.AppendLine($"                    if (!paths.Change(ref visitor, i, {i}, x.{member}, y.{member})) return -1;");
        }
        b.AppendLine("                }")
            .AppendLine("                return count;")
            .AppendLine("            } finally { state = visitor; }")
            .AppendLine("        }");
    }
}

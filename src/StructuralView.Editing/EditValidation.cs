using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView.Editing;

// Schema paths identify validation results. UI controls bind to session addresses.
// スキーマ上のパスをセッション内の行移動に影響されないアドレスに対応付ける。
internal sealed class EditValidation<T>(StructureSchema<T> schema, Dictionary<string, HashSet<int>>? cleanRows, RuleCache? rules)
{
    private readonly RuleCache? cache = rules;
    private readonly Dictionary<E.StructurePath, string> addresses = new();
    private Dictionary<E.StructurePath, object?>? checkedValues = rules is null ? new() : null;
    private readonly List<StructureViolation> issues = [];
    private Dictionary<E.StructurePath, (object Model, IEditFields Fields, Reader Reader)>? originals;

    [RequiresUnreferencedCode("Preserve validation metadata.")]
    internal void Read(IEditFields fields) => new Reader(this, typeof(T), null, E.StructurePath.Root).Read(fields);

    [RequiresUnreferencedCode("Preserve validation metadata.")]
    internal void Complete(T candidate)
    {
        // A factory may replace a row. Recover its original inputs for the normal post-build comparison.
        // ファクトリが行を置換した場合は元の値を読み、通常の構築後検証で照合する。
        bool Checked(E.StructurePath path, object row)
        {
            if (originals == null || !originals.TryGetValue(path, out var original)) return false;
            if (ReferenceEquals(row, original.Model)) return true;
            original.Reader.Capture(original.Fields, path);
            return false;
        }
        issues.AddRange(StructureValidation.ValidateSnapshot(schema, candidate, true, checkedValues, Checked).Issues);
        ReleaseInputs();
    }

    // A rejected commit retains diagnostics until the next edit, not per-row bindings.
    internal void ReleaseInputs()
    {
        originals = null;
        checkedValues = null;
    }

    internal StructureValidationResult Result => new(issues);

    internal IEnumerable<EditProblem> Problems => issues.SelectMany(issue =>
        issue.Paths.Select(path => new EditProblem(addresses.GetValueOrDefault(path.Inner, ""), issue.Message, issue.Warning) { Code = issue.Code, Text = issue.Text }));

    private HashSet<int>? CleanRows(string address)
    {
        if (cleanRows == null) return null;
        if (!cleanRows.TryGetValue(address, out var rows)) cleanRows.Add(address, rows = new());
        return rows;
    }

    private IEnumerable<StructureFieldInfo> Children(StructureFieldInfo? parent) => schema.GetFields(parent);

    [RequiresUnreferencedCode("Preserve validation metadata.")]
    private sealed class Reader(EditValidation<T> owner, Type type, StructureFieldInfo? parent, E.StructurePath initialPath) : IEditVisitor
    {
        private E.StructurePath path = initialPath;
        private readonly Dictionary<string, StructureFieldInfo> fields = owner.Children(parent).ToDictionary(f => f.Id);
        private readonly Dictionary<string, MemberInfo> members = StructureValidation.Members(type);
        private readonly Dictionary<string, (Type Type, object? Value, E.StructurePath Path)> values = new();

        // Only completion can add new targets after the visit. Preview keeps failing rows only.
        // 構築後の検証がないプレビューでは、違反のある行だけアドレスを残す。
        private readonly Dictionary<E.StructurePath, string> targets = owner.cache == null ? owner.addresses : new();

        // The row plan has already checked the attributes. Only recover addresses and original inputs.
        // 行の属性は検証済み。アドレスと照合対象の値だけを復元する。
        private bool capturing;

        internal void Capture(IEditFields source, E.StructurePath row)
        {
            path = row;
            values.Clear();
            capturing = true;
            try { source.Visit(this); }
            finally { capturing = false; }
        }

        internal void Read(IEditFields source)
        {
            int before = owner.issues.Count;
            source.Visit(this);
            // A conversion error defers dependent rules. Calculated values require a built instance.
            // 変換できない値に依存する規則は保留し、計算項目は構築後に検証する。
            StructureValidation.EvaluateRules(type, values, owner.issues, true,
                include: null, owner.cache, path);
            FinishTargets(before);
        }

        private void FinishTargets(int before)
        {
            if (owner.cache == null) return;
            if (owner.issues.Count != before)
                foreach (var target in targets) owner.addresses.Add(target.Key, target.Value);
            targets.Clear();
        }

        private (MemberInfo Member, E.StructurePath Path) Resolve(EditMember field)
        {
            var segment = fields[field.Id].Inner.Member ?? throw new NotSupportedException(field.Id);
            var target = path.Append(segment);
            targets.Add(target, field.Address);
            return (members[segment.Id], target);
        }

        public void Field<V>(EditMember member, EditField<V> field, bool nullable)
        {
            var (info, target) = Resolve(member);
            if (field.InvalidText is not null) return;
            var value = field.Value;
            values.Add(info.Name, (typeof(V), value, target));
            owner.checkedValues?.Add(target, value);
            if (capturing) return;
            foreach (var attribute in StructureValidation.Attributes(info))
            {
                if (!StructureValidation.ValueOnly(attribute)) continue;
                var context = new ValidationContext(this) { DisplayName = info.Name, MemberName = info.Name };
                if (attribute.GetValidationResult(value, context) is { } result)
                    owner.issues.Add(new(attribute.GetType().Name, result.ErrorMessage ?? info.Name, [target], false) { Text = ValidationText.For(info, attribute) });
            }
        }

        public void Display<V>(EditMember member, Func<V> read)
        {
            var (info, target) = Resolve(member);
            // Calling a calculated display accessor can reconstruct the invalid model.
            if (StructureValidation.IsKey(info))
            {
                var value = read();
                values.Add(info.Name, (typeof(V), value, target));
                owner.checkedValues?.Add(target, value);
            }
        }

        public void Group(EditMember member, IEditFields group)
        {
            var (info, target) = Resolve(member);
            var child = info is PropertyInfo p ? p.PropertyType : ((FieldInfo)info).FieldType;
            new Reader(owner, child, fields[member.Id], target).Read(group);
        }

        public void Table<K, V, F>(EditMember member, EditRows<K, V, F> rows, bool scalarRows)
            where K : notnull where F : IEditFields
        {
            var (_, target) = Resolve(member);
            var element = owner.Children(fields[member.Id]).Single(f => !f.IsMapKey);
            var clean = owner.CleanRows(member.Address);
            Reader? reader = null;
            Func<F, V>? model = null;
            Action<V, E.StructurePath, List<StructureViolation>>? validate = null;
            bool planned = false;
            foreach (var (id, key, fieldsForRow, original) in rows.ValidationRows(clean))
            {
                var row = target.Append(E.PathSegment.Key.Create(key));
                if (owner.cache == null) owner.addresses.Add(row, member.Address);
                var count = owner.issues.Count;
                // All rows in this table share the schema placement, but not their input values.
                // 同じ表の列定義を再利用し、行ごとに入力を破棄する。
                reader ??= new Reader(owner, typeof(V), element, row);
                if (original && !planned)
                {
                    planned = true;
                    var accessor = typeof(F).GetMethod("__SVOriginal",
                        BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly, Type.EmptyTypes);
                    if (accessor?.ReturnType == typeof(V) && accessor.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)))
                    {
                        validate = StructureValidation.RowPlan<V>(reader.fields.Values);
                        if (validate != null) model = accessor.CreateDelegate<Func<F, V>>();
                    }
                }
                if (original && model != null)
                {
                    var item = model(fieldsForRow);
                    validate!(item, row, owner.issues);
                    if (owner.issues.Count != count)
                    {
                        reader.Capture(fieldsForRow, row);
                        reader.FinishTargets(count);
                    }
                    else
                    {
                        clean?.Add(id);
                        if (owner.cache == null)
                            (owner.originals ??= new()).Add(row, (item!, fieldsForRow, reader));
                    }
                    continue;
                }
                reader.path = row;
                reader.values.Clear();
                reader.Read(fieldsForRow);
                if (original && count == owner.issues.Count) clean?.Add(id);
            }
        }
    }
}

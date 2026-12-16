namespace Immutive.StructuralView.Engine;

/// <summary>カタログの定義と照合し、複数の入力に再利用できる項目の選択です。</summary>
/// <typeparam name="TSource">入力ルートの宣言型。</typeparam>
internal sealed class PreparedFieldSelection<TSource>
{
    private readonly CatalogPlan<TSource> plan;
    private readonly CatalogPlan<TSource>.PreparedBatch batch;
    private readonly FieldSelection[] selections;

    internal PreparedFieldSelection(FieldCatalog<TSource> catalog, FieldSelection[] selections)
    {
        ArgumentNullException.ThrowIfNull(selections);
        this.selections = selections.ToArray();
        plan = catalog.Plan;
        var bound = new CatalogPlan<TSource>.PreparedSelection[this.selections.Length];
        for (int i = 0; i < bound.Length; i++)
        {
            var selection = this.selections[i];
            ArgumentNullException.ThrowIfNull(selection);
            bound[i] = selection.Bind(catalog);
        }
        batch = new(plan, bound);
    }

    private PreparedFieldSelection(CatalogPlan<TSource> plan, FieldSelection[] selections,
        CatalogPlan<TSource>.PreparedBatch batch)
    {
        this.plan = plan;
        this.selections = selections;
        this.batch = batch;
    }

    internal static PreparedFieldSelection<TSource> Restore(FieldCatalog<TSource> catalog, FieldSelectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Version is not (1 or FieldSelectionSnapshot.CurrentVersion))
            throw new FieldSelectionRestoreException([new(null, null, "Unsupported selection version.")]);
        if (snapshot.Selections.Count == 0)
            throw new FieldSelectionRestoreException([new(null, null, "No selected fields.")]);

        var errors = new List<FieldSelectionError>();
        var bound = new List<CatalogPlan<TSource>.PreparedSelection>();
        var indices = new List<int>();
        foreach (var (index, saved) in snapshot.Selections.Index())
        {
            try
            {
                if (saved is null || !catalog.TryGetField(saved.Reference, out var field) || field.Kind != FieldKind.Scalar)
                    throw new ArgumentException("Expected a known scalar field.");
                bound.Add(catalog.Plan.PrepareTokens(catalog.Resolve(FieldSelectionSnapshot.RequireReference(saved.Reference)),
                    saved.ElementSelectors.Select(Resolve).ToArray()));
                indices.Add(index);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or FormatException or OverflowException)
            {
                errors.Add(new(index, saved?.Reference, error.Message));
            }
        }
        if (bound.Count == 0) throw new FieldSelectionRestoreException(errors);
        var batch = new CatalogPlan<TSource>.PreparedBatch(catalog.Plan, bound, i =>
        {
            int index = indices[i];
            errors.Add(new(index, snapshot.Selections[index].Reference, "Overlapping field selection."));
        });
        if (errors.Count != 0) throw new FieldSelectionRestoreException(errors);

        var selections = new FieldSelection[bound.Count];
        for (int i = 0; i < selections.Length; i++)
        {
            var saved = snapshot.Selections[i];
            var bindings = bound[i].CreateCursor(catalog.Plan).Bindings;
            selections[i] = new(saved.Reference, saved.ElementSelectors.Select((b, j) =>
                ElementSelector.FromBinding<TSource>(b.Scope, bindings[j])).ToArray());
        }
        return new(catalog.Plan, selections, batch);

        CatalogPlan<TSource>.PersistedBinding Resolve(SavedElementSelector binding)
        {
            if (binding?.Scope is null || !catalog.TryGetField(binding.Scope, out var field) || field.Repetition is null)
                throw new ArgumentException("Expected a known repeat scope.");
            var scope = catalog.Resolve(FieldSelectionSnapshot.RequireReference(binding.Scope));
            if (snapshot.Version == 1)
            {
                // v1 did not record how All was aligned or which rule produced a key.
                // ByIndex is the only unambiguous repeat selector in that version.
                if (binding.Match is not null || binding.Kind != SavedRepeatKind.ByIndex)
                    throw new ArgumentException($"Selection version 1 cannot verify matching rules for '{scope}'. Select the field again.");
            }
            else if (binding.Match is not { } match || match.Kind != field.Repetition.Kind ||
                !StringComparer.Ordinal.Equals(match.KeyPolicyId, field.Repetition.KeyPolicyId))
                throw new ArgumentException($"The matching rule for '{scope}' differs or is missing. Select the field again.");
            return binding switch
            {
                { Kind: SavedRepeatKind.All, Index: null, Key: null } => new CatalogPlan<TSource>.PersistedBinding.All(scope),
                { Kind: SavedRepeatKind.ByIndex, Index: int index, Key: null } =>
                    new CatalogPlan<TSource>.PersistedBinding.ByIndex(scope, index),
                { Kind: SavedRepeatKind.ByKey, Index: null, Key: { } token } =>
                    new CatalogPlan<TSource>.PersistedBinding.ByToken(scope, token),
                _ => throw new ArgumentException("Invalid saved repeat binding.")
            };
        }
    }

    /// <summary>現在の選択を入力値や実行時の関数を含まない保存用データに変換します。</summary>
    /// <exception cref="NotSupportedException">条件関数、null キー、標準方式のないキー、または不正な UTF-16 を含む識別子や文字列キーがあります。</exception>
    public FieldSelectionSnapshot Export()
    {
        var saved = new SavedFieldSelection[selections.Length];
        for (int i = 0; i < selections.Length; i++)
        {
            var selection = selections[i];
            var reference = FieldSelectionSnapshot.RequireReference(selection.Reference);
            var selectors = new SavedElementSelector[selection.ElementSelectors.Count];
            for (int j = 0; j < selectors.Length; j++)
                selectors[j] = batch.ExportSelector(i, j, selection.ElementSelectors[j]);
            saved[i] = new(reference, selectors);
        }
        return new(FieldSelectionSnapshot.CurrentVersion, saved);
    }

    /// <summary>選択順に値を遅延取得します。同じ戻り値を再列挙すると入力の評価を共有します。</summary>
    public IEnumerable<FieldValue> Read(TSource source)
        => ReadSession(plan.Open(source));

    // StructuralView exposes tree and selected-value states from one evaluation.
    // Keep both over the same input session so getters and failures are shared.
    internal sealed class Evaluation(PreparedFieldSelection<TSource> selection, CatalogPlan<TSource>.Session input)
    {
        internal PreparedFieldSelection<TSource> Selection => selection;
        internal CatalogPlan<TSource>.Session Input => input;
        internal StructureNode Root() => selection.batch.InspectStructure(input);
        internal IEnumerable<FieldValue> Values => selection.ReadSession(input);
        internal IEnumerable<(int SelectionIndex, CatalogResult Result)> Results => selection.batch.Read(input);
    }

    internal Evaluation Evaluate(TSource source) => new(this, plan.Open(source));

    // ツリーでは欠損した要素を作らないため、片側の値一覧は比較に使った
    // セッションから直接求める。左右の条件判定も比較時と共有する。
    internal (Comparison Comparison, Func<bool, IEnumerable<(int SelectionIndex, CatalogResult Result)>> Values) EvaluateComparison(TSource before, TSource after)
        => CompareSessions(plan.Open(before), plan.Open(after));

    internal (Comparison Comparison, Func<bool, IEnumerable<(int SelectionIndex, CatalogResult Result)>> Values) CompareSessions(
        CatalogPlan<TSource>.Session left, CatalogPlan<TSource>.Session right)
    {
        return (batch.CompareStructure(left, right),
            isBefore => isBefore ? batch.Read(left, right) : batch.Read(right, left));
    }

    private IEnumerable<FieldValue> ReadSession(CatalogPlan<TSource>.Session session, CatalogPlan<TSource>.Session? other = null)
        => batch.Read(session, other).Select(entry =>
        {
            var result = entry.Result;
            return result.Status switch
            {
                CatalogStatus.Present when result.Node is StructureNode.Scalar scalar =>
                    (FieldValue)new FieldValue.Present(entry.SelectionIndex, result.Path, scalar, result.IsMapKey),
                CatalogStatus.Missing => new FieldValue.Missing(entry.SelectionIndex, result.Path),
                CatalogStatus.NullAncestor => new FieldValue.NullAncestor(entry.SelectionIndex, result.Path),
                _ => throw new InvalidOperationException("Invalid field result.")
            };
        });

    /// <summary>単一の入力から選択した項目を元の階層と位置を保ったツリーとして取得します。</summary>
    /// <remarks>条件はこの入力だけで判定し、欠損した要素は作成しません。項目ごとの欠損の確認には Read を使用します。</remarks>
    public StructureNode InspectStructure(TSource source) => batch.InspectStructure(plan.Open(source));

    /// <summary>選択した項目だけを対象に左右の入力を遅延比較します。</summary>
    /// <remarks>辞書のキーだけを選ぶと実効キーの増減を比較します。条件を指定すると左右の少なくとも一方が条件に一致した要素を比較します。</remarks>
    public Comparison CompareStructure(TSource before, TSource after)
        => batch.CompareStructure(plan.Open(before), plan.Open(after));
}

/// <summary>選択した単一値への到達結果です。</summary>
internal abstract class FieldValue
{
    private FieldValue(int selectionIndex, StructurePath path)
    {
        SelectionIndex = selectionIndex;
        Path = path;
    }

    /// <summary>この結果に対応する元の指定の 0 始まりの位置です。</summary>
    public int SelectionIndex { get; }

    /// <summary>実際に到達したパスです。欠損時は親のコレクションまでを示します。</summary>
    public StructurePath Path { get; }

    /// <summary>目的の項目に到達しました。値自体が null の場合も含みます。</summary>
    public sealed class Present : FieldValue
    {
        internal Present(int selectionIndex, StructurePath path, StructureNode.Scalar scalar, bool isMapKey)
            : base(selectionIndex, path)
        {
            Scalar = scalar;
            IsMapKey = isMapKey;
        }

        /// <summary>到達した項目の値ノードです。</summary>
        public StructureNode.Scalar Scalar { get; }

        /// <summary>同じパスを持つ辞書のキーと値を区別します。キーの場合は true です。</summary>
        public bool IsMapKey { get; }

        /// <summary>到達したパスと表示設定を使い、比較結果と同じ規則で値を表示します。</summary>
        public string GetDisplayValue(PresentationContext context, PresentationConfiguration? options = null)
        {
            ArgumentNullException.ThrowIfNull(context);
            return ProjectionPresentation.ValueAt(Scalar, new(Scalar, Path, null), context, options?.Rules);
        }
    }

    /// <summary>指定した位置またはキーに対応する要素がありません。</summary>
    public sealed class Missing : FieldValue
    {
        internal Missing(int selectionIndex, StructurePath path) : base(selectionIndex, path) { }
    }

    /// <summary>途中のオブジェクトやコレクションが null のため項目に到達できません。</summary>
    public sealed class NullAncestor : FieldValue
    {
        internal NullAncestor(int selectionIndex, StructurePath path) : base(selectionIndex, path) { }
    }
}

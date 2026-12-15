using System.ComponentModel;
using System.Runtime.CompilerServices;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>生成器が配列の読み取り処理を定義に結び付けるための基底クラスです。</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class StructureGeneratedRows<TRow>
{
    /// <summary>項目の定義とその項目を直接読む処理を同じスキーマに登録します。</summary>
    protected StructureSchema<TRow> Define(string id, Action<StructureBuilder<TRow>> define)
        => StructureSchema.Define(id, define, this);

    /// <summary>位置で照合する行の通知に使用するパスを組み立てます。</summary>
    protected readonly ref struct RowPaths
    {
        private readonly E.StructurePath parent;
        private readonly ReadOnlySpan<E.PathSegment.Member> members;
        internal RowPaths(E.StructurePath parent, E.MemberLayout layout)
        {
            this.parent = parent;
            members = layout.Members.AsSpan();
        }

        /// <summary>指定した行の位置を取得します。</summary>
        public StructureVisitPath Row(int index) => new(new E.VisitPath(parent, index, null));

        /// <summary>ID の序数順で指定した項目の位置を取得します。</summary>
        public StructureVisitPath Field(int index, int slot) => new(new E.VisitPath(parent, index, null).Field(members[slot]));

        /// <summary>既定の比較で値が異なる場合にだけ変更を通知します。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Change<TVisitor, TValue>(ref TVisitor visitor, int index, int slot, TValue before, TValue after)
            where TVisitor : IStructureChangeVisitor
            => EqualityComparer<TValue>.Default.Equals(before, after) || visitor.Modified(Field(index, slot), before, after);
    }

    /// <summary>値を通知し、処理済みの行数を返します。受け手が停止した場合は -1 を返します。</summary>
    protected abstract int VisitValues<TVisitor>(TRow[] rows, in RowPaths paths, ref TVisitor state)
        where TVisitor : IStructureValueVisitor;

    /// <summary>先頭の count 行を比較し、処理済みの行数を返します。受け手が停止した場合は -1 を返します。</summary>
    protected abstract int VisitChanges<TVisitor>(TRow[] before, TRow[] after, int count, in RowPaths paths, ref TVisitor state)
        where TVisitor : IStructureChangeVisitor;

    internal int RunValues<TVisitor>(TRow[] rows, E.StructurePath parent, E.MemberLayout layout, ref TVisitor visitor)
        where TVisitor : IStructureValueVisitor => VisitValues(rows, new(parent, layout), ref visitor);

    internal int RunChanges<TVisitor>(TRow[] before, TRow[] after, int count, E.StructurePath parent, E.MemberLayout layout,
        ref TVisitor visitor) where TVisitor : IStructureChangeVisitor
        => VisitChanges(before, after, count, new(parent, layout), ref visitor);
}

using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Immutive.StructuralView.Editing")]
[assembly: InternalsVisibleTo("Immutive.StructuralView.Validation")]

namespace Immutive.StructuralView;

internal sealed partial class DefinitionContext
{
    // Resolve at the placement, including repeated elements and overridden comparisons.
    internal IEqualityComparer<T> EditComparer<T>(DefinitionPath path) =>
        (fieldRules.Count == 0 ? null : Rule<T>(path).Comparer) ?? EqualityComparer<T>.Default;
}

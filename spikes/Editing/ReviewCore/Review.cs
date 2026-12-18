using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

public sealed partial class StructureComparison
{
    // Spike only. Preserve the full path when presentation depends on placement.
    public StructureDisplayComparison ForReview(StructureStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        var options = style.Projection();
        if (!style.DifferencesOnly || options is null || options.Rules.UseDefaults ||
            !options.Rules.Types.IsEmpty || !options.Rules.Members.IsEmpty ||
            !options.Rules.Paths.IsEmpty || options.Rules.ElementPaths is not null)
            return ForDisplay(style);

        var projected = E.ProjectionEngine.Project(inner, changesOnly: true, summarizeOrder: true);
        var builder = new DisplayTreeBuilder(style.Context(),
            style.Configuration(presentation, comparison: true, columnRules: options.Rules));
        return new(projected, Changes, builder, builder);
    }
}

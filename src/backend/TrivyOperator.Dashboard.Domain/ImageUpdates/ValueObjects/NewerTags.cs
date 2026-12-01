using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

// the newest same-shape tag per level, relative to the running tag; a level that does not exist for the shape stays
// null (a "1.29" tag has no Patch, a "20241101" tag has only Major)
// - Patch: same first two components, newer (3 or more components)
// - Minor: same first component, greater second component (2 or more components)
// - Major: greater first component
public sealed record NewerTags(ImageTag? Patch, ImageTag? Minor, ImageTag? Major)
{
    public static NewerTags None { get; } = new(null, null, null);

    public bool Any => Patch is not null || Minor is not null || Major is not null;
}

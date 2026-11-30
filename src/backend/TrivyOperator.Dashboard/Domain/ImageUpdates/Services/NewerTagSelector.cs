using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.ImageUpdates.Services;

// picks, from a fetched tag list, the newest same-shape tag per level (see NewerTags); the list is not kept
// tags that are not versions (latest, sha256-<hex>.sig / .att / .sbom) or have another shape are skipped
public static class NewerTagSelector
{
    public static NewerTags Select(TagVersion current, IEnumerable<string> tags)
    {
        TagVersion? patch = null;
        TagVersion? minor = null;
        TagVersion? major = null;
        int count = current.Components.Count;

        foreach (string tag in tags)
        {
            if (!TagVersion.TryParse(tag, out TagVersion candidate) ||
                !candidate.HasSameShape(current) ||
                candidate.CompareTo(current) <= 0)
            {
                continue;
            }

            if (candidate.Components[0] > current.Components[0])
            {
                major = Newest(major, candidate);
            }
            else if (count >= 2 && candidate.Components[1] > current.Components[1])
            {
                // same first component (it is not greater, and the candidate is newer)
                minor = Newest(minor, candidate);
            }
            else if (count >= 3 && candidate.Components[1] == current.Components[1])
            {
                patch = Newest(patch, candidate);
            }
        }

        return new NewerTags(ToTag(patch), ToTag(minor), ToTag(major));
    }

    private static TagVersion Newest(TagVersion? best, TagVersion candidate) =>
        best is { } value && value.CompareTo(candidate) >= 0 ? value : candidate;

    private static ImageTag? ToTag(TagVersion? version) => version is { } value ? new ImageTag(value.Tag) : null;
}

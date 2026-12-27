using System.Globalization;
using System.Text.RegularExpressions;

namespace TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

// a tag split into an optional "v" prefix, a numeric core and a literal suffix:
// "1.29-alpine3.22-perl" -> ("", [1, 29], "-alpine3.22-perl"), "v2.0.1" -> ("v", [2, 0, 1], "")
// tags without a leading numeric core (latest, sha-abc, sha256-<hex>.sig) are not versions; neither are the ones
// whose suffix contains "latest" (2019-latest): they move like latest does
// two versions are comparable only when they have the same shape: same prefix, same number of components, same suffix;
// with one component also both a date or both not (3 and 20250108 can be in one repository, e.g. alpine)
public readonly partial record struct TagVersion
{
    private const int MaxComponents = 8;
    private const string Latest = "latest";

    private static readonly char[] SuffixSeparators = ['-', '.', '_', '+',];

    private TagVersion(string prefix, long[] components, string suffix, string tag)
    {
        Prefix = prefix;
        Components = components;
        Suffix = suffix;
        Tag = tag;
    }

    public string Prefix { get; }
    public IReadOnlyList<long> Components { get; }
    public string Suffix { get; }
    public string Tag { get; }

    // the suffix has a pre-release segment: split on - . _ +, a segment that is one of the PreReleaseRegex words (any
    // case), optionally followed by digits (rc1, beta2): 10.6.0-alpha.42, 10.5.0-beta.1-21, 8.0.0-e2ce6361-SNAPSHOT;
    // a bare number (0.2.1-10, a build revision) is not one, nor is a distro (8.3.17-noble, 1.29-alpine)
    public bool IsPreRelease =>
        !string.IsNullOrEmpty(Suffix) &&
        Suffix.Split(SuffixSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Any(static x => PreReleaseRegex().IsMatch(x));

    // a single number that reads as yyyyMMdd
    private bool IsDate => Components.Count == 1 &&
                           DateTime.TryParseExact(
                               Components[0].ToString(CultureInfo.InvariantCulture),
                               "yyyyMMdd",
                               CultureInfo.InvariantCulture,
                               DateTimeStyles.None,
                               out _
                           );

    // equality by the tag text (Components is a list, so the generated equality would compare references)
    public bool Equals(TagVersion other) => string.Equals(Tag, other.Tag, StringComparison.Ordinal);

    public static bool TryParse(string? tag, out TagVersion version)
    {
        version = default;

        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        Match match = TagVersionRegex().Match(tag);

        if (!match.Success)
        {
            return false;
        }

        string suffix = match.Groups["suffix"].Value;

        if (suffix.Contains(Latest, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string[] parts = match.Groups["core"].Value.Split('.');

        if (parts.Length > MaxComponents)
        {
            return false;
        }

        long[] components = new long[parts.Length];

        for (int i = 0; i < parts.Length; i++)
        {
            // a component too long for a long (e.g. a timestamp with nanoseconds) is not a version
            if (!long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out components[i]))
            {
                return false;
            }
        }

        version = new TagVersion(match.Groups["prefix"].Value, components, suffix, tag);

        return true;
    }

    public bool HasSameShape(TagVersion other) =>
        Prefix == other.Prefix &&
        Components.Count == other.Components.Count &&
        Suffix == other.Suffix &&
        IsDate == other.IsDate;

    // by components, left to right; meaningful only for versions with the same shape
    public int CompareTo(TagVersion other)
    {
        int count = Math.Min(Components.Count, other.Components.Count);

        for (int i = 0; i < count; i++)
        {
            int result = Components[i].CompareTo(other.Components[i]);

            if (result != 0)
            {
                return result;
            }
        }

        return Components.Count.CompareTo(other.Components.Count);
    }

    public override int GetHashCode() => Tag?.GetHashCode(StringComparison.Ordinal) ?? 0;

    public override string ToString() => Tag;

    // the core is greedy, so it takes all the leading numbers; the suffix never starts with a digit
    [GeneratedRegex(@"^(?<prefix>v?)(?<core>[0-9]+(?:\.[0-9]+)*)(?<suffix>(?![0-9]).*)$")]
    private static partial Regex TagVersionRegex();

    // one suffix segment that marks a pre-release (a fixed list)
    [GeneratedRegex(@"^(?:alpha|beta|rc|preview|pre|dev|snapshot|nightly|canary)[0-9]*$", RegexOptions.IgnoreCase)]
    private static partial Regex PreReleaseRegex();
}

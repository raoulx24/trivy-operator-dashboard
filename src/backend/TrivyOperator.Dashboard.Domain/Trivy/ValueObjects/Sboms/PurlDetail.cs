using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;

// a purl found in the sbom reports, shared by all the images that contain it (see ImagePurls)
// - the stored instance is the canonical one: the images keep its Purl, so the purl string is held once
// - the licenses are the ones of the newest report that had the purl
// - equality compares the licenses by content, so an unchanged purl keeps its stored (canonical) instance
public sealed record PurlDetail : IDetail<Purl>
{
    // the licenses are few and repeat across purls: the instances and the lists are shared, never removed
    private static readonly ConcurrentDictionary<License, License> LicensePool = new();
    private static readonly ConcurrentDictionary<string, License[]> LicenseListPool = new(StringComparer.Ordinal);

    private PurlDetail(Purl id, License[] licenses)
    {
        Id = id;
        Licenses = licenses;
    }

    public IReadOnlyList<License> Licenses { get; }

    public Purl Id { get; }

    public bool Equals(PurlDetail? other) =>
        other is not null && Id == other.Id && Licenses.SequenceEqual(other.Licenses);

    // licenses: expressions as they are, else by id, else by name (no url); duplicates are removed, the order is
    // ordinal (expressions, then ids, then names), so the same set gives the same shared list
    // expressions are kept whole (split by the readers): the distinct ones are few (tens in a real cluster)
    public static PurlDetail Create(Purl id, IEnumerable<License> licenses)
    {
        License[] slim =
        [
            .. licenses
                .Select(static x => x.IsExpression ? x : x.Id is not null ? License.FromIdOrName(x.Id, null, null)
                    : License.FromIdOrName(null, x.Name, null)
                )
                .OfType<License>()
                .Distinct()
                .OrderBy(static x => Rank(x))
                .ThenBy(static x => x.Expression ?? x.Id ?? x.Name, StringComparer.Ordinal),
        ];

        if (slim.Length == 0)
        {
            return new PurlDetail(id, []);
        }

        string key = string.Join(
            '\n',
            slim.Select(static x =>
                x.IsExpression ? $"e:{x.Expression}" : x.Id is not null ? $"i:{x.Id}" : $"n:{x.Name}"
            )
        );

        License[] shared = LicenseListPool.GetOrAdd(
            key,
            static (_, list) => [.. list.Select(static x => LicensePool.GetOrAdd(x, x)),],
            slim
        );

        return new PurlDetail(id, shared);
    }

    public override int GetHashCode() => Id.GetHashCode();

    private static int Rank(License license) => license.IsExpression ? 0 : license.Id is not null ? 1 : 2;
}

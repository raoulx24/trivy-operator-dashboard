namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Options;

// on demand, per advisory - the vulnerability ids that are not CVEs (GHSA, GO, RUSTSEC, DLA...); the CVEs have CVE
// Details. Only successful lookups are cached, until the whole cache expires (InMemoryCache:AdvisoryDetails -
// ExpireInMinutes without any read, or MaxAgeInMinutes since loaded)
// the provider is OSV.dev (section AdvisoryDetails:Osv); each lookup sends the advisory id to it
// AllowAnyId - any id can be looked up, not only the ones in the vulnerability reports: the dashboard becomes a proxy
// to the provider; the lookups then need no vulnerability reports. Read at startup for the composition
public class AdvisoryDetailsOptions
{
    public bool Enabled { get; init; } = true;
    public bool AllowAnyId { get; init; }
}

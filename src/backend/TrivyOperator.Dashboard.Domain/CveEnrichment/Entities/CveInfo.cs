using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;

// the enrichment of one CVE; each source writes only its own part
// a null part means the source did not process the CVE yet (or the source is disabled)
public sealed record CveInfo(
    CveId Id,
    VulnerabilitySourceResult<KevEntry>? Kev,
    VulnerabilitySourceResult<EpssScore>? Epss,
    VulnerabilitySourceResult<EuvdEntry>? Euvd
)
{
    public static CveInfo Empty(CveId id) => new(id, null, null, null);
}

using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;

// the public record of one advisory that is not a CVE (GHSA, GO, RUSTSEC, PYSEC, DLA...), from OSV.dev - fetched on
// demand (vulnerability overview); the CVEs have CVE Details
// only what the dialog shows; the affected packages and ranges are not kept (the reports already say what is affected)
// Summary - may be empty (not all the sources give one); Description - the OSV details (markdown, shown as text)
// Withdrawn - set when the source withdrew the advisory; it is still shown (the reports may still list it)
// Aliases - the same vulnerability under other ids (e.g. the CVE of a GHSA)
// Upstream - the ids the advisory is based on, not the same vulnerability (e.g. the CVEs a USN fixes)
// Severity - only when the source states one for the advisory (e.g. the GHSA severity); never derived from a vector
// Severities - the vectors, as given; no score is calculated
// Weaknesses - distinct CWE ids, only when the source gives them (GHSA)
// References - the OSV reference type is the only tag
public sealed record AdvisoryDetailsInfo(
    VulnerabilityId Id,
    string Summary,
    string Description,
    Timestamp? Published,
    Timestamp? LastModified,
    Timestamp? Withdrawn,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> Upstream,
    Severity? Severity,
    IReadOnlyList<AdvisoryDetailsSeverity> Severities,
    IReadOnlyList<string> Weaknesses,
    IReadOnlyList<CveDetailsReference> References
);

// one severity entry, as OSV gives it
// Type - CVSS_V2, CVSS_V3, CVSS_V4, Ubuntu...
// Vector - the CVSS vector string, or the value itself for the other types (e.g. the Ubuntu priority)
public sealed record AdvisoryDetailsSeverity(string Type, string Vector);

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Models;

// outcome of an advisory details lookup; Advisory is set only for Found (its status is Ok, or Error - e.g. rate
// limited)
public sealed record AdvisoryDetailsResult(AdvisoryDetailsLookupOutcome Outcome, AdvisoryDetailsDto? Advisory)
{
    public static AdvisoryDetailsResult Found(AdvisoryDetailsDto advisory) =>
        new(AdvisoryDetailsLookupOutcomes.Found, advisory);

    public static AdvisoryDetailsResult Of(AdvisoryDetailsLookupOutcome outcome) => new(outcome, null);
}

// - Found: the provider was asked (or answered from the cache); the dto says Ok or Error
// - InvalidId: empty, or a CVE id (those are for CVE Details)
// - NotSubject: not in the current vulnerability reports - the provider is not asked
// - NotListed: the provider has no record of it (not cached - it may show up later); also the Debian temporary ids
//   (TEMP-...), without asking the provider - they are not for external reference
// - Disabled: advisory details lookups are disabled (or there are no vulnerability reports)
public readonly record struct AdvisoryDetailsLookupOutcome
{
    private const string Sentinel = "N/A";

    private static readonly HashSet<string> KnownValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "Found",
        "InvalidId",
        "NotSubject",
        "NotListed",
        "Disabled",
    };

    public AdvisoryDetailsLookupOutcome(string? value)
    {
        Value = value is not null && KnownValues.TryGetValue(value.Trim(), out string? known) ? known : Sentinel;
    }

    public AdvisoryDetailsLookupOutcome()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public static class AdvisoryDetailsLookupOutcomes
{
    public static readonly AdvisoryDetailsLookupOutcome Found = new("Found");
    public static readonly AdvisoryDetailsLookupOutcome InvalidId = new("InvalidId");
    public static readonly AdvisoryDetailsLookupOutcome NotSubject = new("NotSubject");
    public static readonly AdvisoryDetailsLookupOutcome NotListed = new("NotListed");
    public static readonly AdvisoryDetailsLookupOutcome Disabled = new("Disabled");
}

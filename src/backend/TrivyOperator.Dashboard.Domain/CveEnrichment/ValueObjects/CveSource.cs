namespace TrivyOperator.Dashboard.Domain.CveEnrichment.ValueObjects;

// the external source a piece of CVE enrichment comes from
// the values come from the known set, so they are already interned literals
public readonly record struct CveSource
{
    private const string Sentinel = "N/A";

    private static readonly HashSet<string> KnownValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "Kev",
        "Epss",
        "Euvd",
        "Circl",
    };

    public CveSource(string? value)
    {
        Value = value is not null && KnownValues.TryGetValue(value.Trim(), out string? known) ? known : Sentinel;
    }

    public CveSource()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public static class CveSources
{
    public static readonly CveSource Kev = new("Kev");
    public static readonly CveSource Epss = new("Epss");

    public static readonly CveSource Euvd = new("Euvd");

    // not implemented - kept as domain only, maybe later (on demand, per CVE, without a cache)
    public static readonly CveSource Circl = new("Circl");
}

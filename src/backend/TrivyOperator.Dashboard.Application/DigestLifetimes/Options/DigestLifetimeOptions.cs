namespace TrivyOperator.Dashboard.Application.DigestLifetimes.Options;

// section "DigestLifetimes"
public class DigestLifetimeOptions
{
    // a digest no longer running is kept this long after it was last seen in the cluster (0: never removed); long
    // enough to keep the digest a tag ran before (the drift compares it with the one running now)
    public int RetentionInDays { get; init; } = 60;

    public int RetentionRunIntervalInMinutes { get; init; } = 60;
}

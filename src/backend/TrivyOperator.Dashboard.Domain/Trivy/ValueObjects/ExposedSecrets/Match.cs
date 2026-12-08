namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ExposedSecrets;

public readonly record struct Match
{
    private const string Sentinel = "N/A";

    public Match(string value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public Match()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

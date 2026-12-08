namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ClusterCompliance;

public readonly record struct ComplianceTitle
{
    private const string Sentinel = "N/A";

    public ComplianceTitle(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public ComplianceTitle()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

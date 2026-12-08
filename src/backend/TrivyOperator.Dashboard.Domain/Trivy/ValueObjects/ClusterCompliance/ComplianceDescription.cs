namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ClusterCompliance;

public readonly record struct ComplianceDescription
{
    private const string Sentinel = "N/A";

    public ComplianceDescription(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public ComplianceDescription()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

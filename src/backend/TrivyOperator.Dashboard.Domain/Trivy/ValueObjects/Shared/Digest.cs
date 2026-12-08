namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

public readonly record struct Digest
{
    private const string Sentinel = "n/a";

    public Digest(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim().ToLowerInvariant();
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

namespace TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

public readonly record struct ResourceName
{
    private const string Sentinel = "n/a";

    public ResourceName(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim().ToLowerInvariant();
    }

    public ResourceName()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

namespace TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

public readonly record struct ContainerName
{
    private const string Sentinel = "n/a";

    public ContainerName(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim().ToLowerInvariant();
    }

    public ContainerName()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

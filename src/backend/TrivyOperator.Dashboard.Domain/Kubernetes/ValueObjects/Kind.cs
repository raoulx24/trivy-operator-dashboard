namespace TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

public readonly record struct Kind
{
    private const string Sentinel = "N/A";

    public Kind(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : string.Intern(value.Trim());
    }

    public Kind()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

namespace TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

public readonly record struct ContextName
{
    private const string Sentinel = "";

    public ContextName(string? value)
    {
        Value = string.Intern(value?.Trim() ?? Sentinel);
    }

    public ContextName()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsUnset => string.IsNullOrEmpty(Value);

    public override string ToString() => Value;
}

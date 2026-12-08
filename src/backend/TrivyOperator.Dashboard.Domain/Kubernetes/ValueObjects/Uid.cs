namespace TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

public readonly record struct Uid
{
    public Uid(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        Value = value.ToLowerInvariant();
    }

    public Uid(Guid value)
    {
        Value = value.ToString().ToLowerInvariant();
    }

    public string Value { get; }

    public static Uid CreateUid() => new(Guid.NewGuid());

    public override string ToString() => Value;
}

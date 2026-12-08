namespace TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

public readonly record struct ResourceUrl
{
    private const string Sentinel = "n/a";

    public ResourceUrl(string? value)
    {
        Uri.TryCreate(value, UriKind.Absolute, out Uri? uri);

        Value = uri;
        InitialValue = string.IsNullOrWhiteSpace(value) ? Sentinel : value;
    }

    public Uri? Value { get; }
    public string InitialValue => field ?? Sentinel;
    public bool IsValid => Value is not null;

    public override string ToString() => InitialValue ?? string.Empty;
}

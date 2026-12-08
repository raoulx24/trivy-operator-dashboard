namespace TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;

// endoflife.date product identifier (e.g. alpine-linux, rhel)
public readonly record struct ProductId
{
    private const string Sentinel = "N/A";

    public ProductId(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim().ToLowerInvariant();
    }

    public ProductId()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

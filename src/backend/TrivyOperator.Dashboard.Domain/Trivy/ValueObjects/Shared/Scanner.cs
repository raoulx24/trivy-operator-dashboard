namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

public sealed record Scanner(ScannerName Name, ScannerVendor Vendor, ScannerVersion Version);

public readonly record struct ScannerName
{
    private const string Sentinel = "N/A";

    public ScannerName(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : string.Intern(value.Trim());
    }

    public ScannerName()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public readonly record struct ScannerVendor
{
    private const string Sentinel = "N/A";

    public ScannerVendor(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : string.Intern(value.Trim());
    }

    public ScannerVendor()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public readonly record struct ScannerVersion
{
    private const string Sentinel = "N/A";

    public ScannerVersion(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : string.Intern(value.Trim());
    }

    public ScannerVersion()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

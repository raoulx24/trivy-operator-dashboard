using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;

public sealed record SbomMetadata
{
    private const string Sentinel = "n/a";

    public SbomMetadata(
        string bomFormat,
        string specVersion,
        SbomSerialNumber serialNumber,
        int version,
        Timestamp generatedAt
    )
    {
        BomFormat = string.IsNullOrWhiteSpace(bomFormat) ? Sentinel : string.Intern(bomFormat.Trim());

        SpecVersion = string.IsNullOrWhiteSpace(specVersion) ? Sentinel : string.Intern(specVersion.Trim());

        SerialNumber = serialNumber;

        Version = version;

        GeneratedAt = generatedAt;
    }

    public string BomFormat { get; }
    public string SpecVersion { get; }
    public SbomSerialNumber SerialNumber { get; }
    public int Version { get; }
    public Timestamp GeneratedAt { get; }
}

public readonly record struct SbomSerialNumber
{
    private const string Sentinel = "N/A";

    public SbomSerialNumber(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public SbomSerialNumber()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

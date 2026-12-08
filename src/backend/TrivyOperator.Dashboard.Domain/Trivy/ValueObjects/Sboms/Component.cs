using System.Collections.Immutable;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;

public sealed record Component(
    ComponentId Id,
    ComponentName Name,
    ComponentVersion Version,
    ComponentType Type,
    Purl? Purl,
    Supplier? Supplier,
    IReadOnlyList<License> Licenses,
    IReadOnlyList<ComponentProperty> Properties,
    ImmutableArray<ComponentId> DependsOnIds,
    int? LayerIndex
);

public readonly record struct ComponentId
{
    private const string Sentinel = "n/a";

    public ComponentId(string value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public ComponentId()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public readonly record struct ComponentName
{
    private const string Sentinel = "n/a";

    public ComponentName(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public ComponentName()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public readonly record struct ComponentVersion
{
    private const string Sentinel = "n/a";

    public ComponentVersion(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public ComponentVersion()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public readonly record struct ComponentType
{
    private const string Sentinel = "n/a";

    public ComponentType(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public ComponentType()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

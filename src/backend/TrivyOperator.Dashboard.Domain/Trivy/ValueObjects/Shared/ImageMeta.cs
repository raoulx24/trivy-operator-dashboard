namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

public sealed record ImageMeta
{
    public ImageMeta(ImageRegistry registry, ImageRepository repo, ImageTag tag)
    {
        Registry = registry;
        Repo = repo;
        Tag = tag;
    }

    public ImageMeta()
        : this(new ImageRegistry(), new ImageRepository(), new ImageTag())
    {
    }

    public ImageRegistry Registry { get; } = new();
    public ImageRepository Repo { get; } = new();
    public ImageTag Tag { get; } = new();
}

public readonly record struct ImageRegistry
{
    private const string Sentinel = "n/a";

    public ImageRegistry(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim().ToLowerInvariant();
    }

    public ImageRegistry()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public readonly record struct ImageRepository
{
    private const string Sentinel = "n/a";

    public ImageRepository(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim().ToLowerInvariant();
    }

    public ImageRepository()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

public readonly record struct ImageTag
{
    private const string Sentinel = "n/a";

    public ImageTag(string? value)
    {
        Value = string.IsNullOrWhiteSpace(value) ? Sentinel : value.Trim();
    }

    public ImageTag()
        : this(Sentinel)
    {
    }

    public string Value => field ?? Sentinel;
    public bool IsValid => Value != Sentinel;

    public override string ToString() => Value;
}

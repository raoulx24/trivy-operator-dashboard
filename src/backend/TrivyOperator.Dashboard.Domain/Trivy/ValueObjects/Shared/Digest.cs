using System.Security.Cryptography;
using System.Text;

namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

public readonly record struct Digest
{
    private const string Sentinel = "n/a";
    private const string StandInPrefix = "no-digest:";

    public Digest(string? value)
    {
        string text = (value ?? string.Empty).Trim().ToLowerInvariant();

        // a missing one keeps no text, so it equals default and new Digest()
        Value = text is "" or Sentinel ? null! : text;
    }

    public string Value => field ?? Sentinel;

    // a real digest; false for a missing one and for a stand-in, which identifies a report but not a build
    public bool IsValid => Value != Sentinel && !IsStandIn;
    public bool IsStandIn => Value.StartsWith(StandInPrefix, StringComparison.Ordinal);

    // the id of an image whose report has no digest (e.g. loaded on the node, not pulled): different images must not share
    // one id; made from registry, repository and tag, so two builds of the same tag still share it
    // hashed: the value goes through URLs and is lower cased, while tags are case sensitive
    public static Digest StandInFor(ImageMeta image)
    {
        string name = $"{image.Registry.Value}/{image.Repo.Value}:{image.Tag.Value}";

        return new Digest(StandInPrefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name))));
    }

    public override string ToString() => Value;
}

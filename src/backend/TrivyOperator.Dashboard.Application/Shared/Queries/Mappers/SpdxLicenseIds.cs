using System.Collections.Frozen;

namespace TrivyOperator.Dashboard.Application.Shared.Queries.Mappers;

// the license ids of the SPDX License List (SpdxLicenseIds.txt, one per line), version 3.23: the one in the schema of
// CycloneDX 1.6, which refuses any other id; a newer id is not known here and is exported as a name, which is valid
public static class SpdxLicenseIds
{
    private const string ResourceName = "SpdxLicenseIds.txt";
    private const string RefPrefix = "LicenseRef-";

    private static readonly Lazy<FrozenDictionary<string, string>> Ids = new(Load);

    // the id as SPDX writes it (the case does not matter in SPDX, but it does in the schema); null when it is not one
    public static string? Find(string? id) => id is null ? null : Ids.Value.GetValueOrDefault(id);

    // the id as a term of an SPDX expression: "LicenseRef-..." when it is not in the list
    public static string ToExpressionTerm(string id)
    {
        // "or later", allowed after any id
        if ((Find(id) ?? (id.EndsWith('+') ? Find(id[..^1]) : null)) is { } known)
        {
            return id.EndsWith('+') && !known.EndsWith('+') ? $"{known}+" : known;
        }

        string name = id.StartsWith(RefPrefix, StringComparison.Ordinal) ? id[RefPrefix.Length..] : id;

        // only letters, digits, dots and hyphens are allowed
        return RefPrefix + string.Concat(name.Select(static x => char.IsAsciiLetterOrDigit(x) || x == '.' ? x : '-'));
    }

    public static bool IsRef(string term) => term.StartsWith(RefPrefix, StringComparison.Ordinal);

    private static FrozenDictionary<string, string> Load()
    {
        using Stream stream = typeof(SpdxLicenseIds).Assembly.GetManifestResourceStream(ResourceName) ??
                              throw new InvalidOperationException($"The resource {ResourceName} is missing.");
        using StreamReader reader = new(stream);

        return reader.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToFrozenDictionary(static x => x, StringComparer.OrdinalIgnoreCase);
    }
}

namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;

// a component license, in one of the two CycloneDX forms:
// - a single license: id (SPDX) and/or name, optional url
// - an SPDX expression (e.g. "MIT OR Apache-2.0"), kept as it came; splitting it is the reader's concern
// the id is interned (few, repeated); the expression is not (a combination, not a bounded set)
public sealed record License
{
    public string? Id { get; }
    public string? Name { get; }
    public Uri? Url { get; }
    public string? Expression { get; }

    public bool IsExpression => Expression is not null;

    private License(string? id, string? name, Uri? url, string? expression)
    {
        Id = id;
        Name = name;
        Url = url;
        Expression = expression;
    }

    // null when both id and name are empty
    public static License? FromIdOrName(string? id, string? name, Uri? url)
    {
        string? cleanId = string.IsNullOrWhiteSpace(id) ? null : string.Intern(id.Trim());
        string? cleanName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();

        return cleanId is null && cleanName is null ? null : new License(cleanId, cleanName, url, null);
    }

    // null when the expression is empty
    public static License? FromExpression(string? expression)
        => string.IsNullOrWhiteSpace(expression) ? null : new License(null, null, null, expression.Trim());
}

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;

namespace TrivyOperator.Dashboard.Application.Shared.Queries.Mappers;

// licenses as the readers (api, search, exports) see them; the domain keeps them as they came
public static partial class LicenseLabels
{
    // split results of the texts that had an operator; few and repeated (tens of distinct ones in a real cluster),
    // so the parts are allocated once; never removed, like the PurlDetail license pool
    private static readonly ConcurrentDictionary<string, string[]> SplitCache = new(StringComparer.Ordinal);

    // display labels of one license:
    // - an expression is split into its terms, a name too (Trivy puts expressions in names as well)
    // - the split is on uppercase " AND " / " OR " only: lowercase ones are text ("... and IBM-as-is")
    // - "X WITH Y" stays one label: the exception changes the license, it is not a license
    // - the AND / OR meaning is lost on purpose: the labels say which licenses are present
    public static IEnumerable<string> ToLabels(this License license)
    {
        if (license.Expression is { } expression)
        {
            return Split(expression);
        }

        if (license.Id is { } id)
        {
            return [id,];
        }

        return license.Name is { } name ? Split(name) : [];
    }

    // the labels of several licenses, de-duplicated (ordinal), first occurrence order kept
    public static IReadOnlyList<string> ToLabels(this IEnumerable<License> licenses) =>
    [
        .. licenses.SelectMany(static x => x.ToLabels()).Distinct(StringComparer.Ordinal),
    ];

    // one SPDX expression for several licenses (expressions and ids; names are not SPDX and are skipped):
    // a single term as it is, several joined with AND, the compound ones in parentheses; null when there is none
    // an id that is not in the SPDX list is written as "LicenseRef-..."
    public static string? ToSpdxExpression(this IEnumerable<License> licenses)
    {
        string[] terms =
        [
            .. licenses
                .Select(static x => x.Expression ?? (x.Id is null ? null : SpdxLicenseIds.ToExpressionTerm(x.Id)))
                .OfType<string>()
                .Distinct(StringComparer.Ordinal),
        ];

        return terms.Length switch
        {
            0 => null,
            1 => terms[0],
            _ => string.Join(" AND ", terms.Select(static x => OperatorRegex().IsMatch(x) ? $"({x})" : x)),
        };
    }

    private static string[] Split(string text)
    {
        if (!OperatorRegex().IsMatch(text))
        {
            return [text,];
        }

        return SplitCache.GetOrAdd(
            text,
            static x =>
            [
                .. OperatorRegex()
                    .Split(x)
                    .Select(TrimOuterParentheses)
                    .Where(static part => part.Length > 0)
                    .Distinct(StringComparer.Ordinal),
            ]
        );
    }

    // "(MIT" -> "MIT", "Apache-2.0))" -> "Apache-2.0"; balanced ones are part of the text and stay ("Foo (bar)")
    private static string TrimOuterParentheses(string part)
    {
        string result = part.Trim();

        while (result.StartsWith('(') && Count(result, '(') > Count(result, ')'))
        {
            result = result[1..].TrimStart();
        }

        while (result.EndsWith(')') && Count(result, ')') > Count(result, '('))
        {
            result = result[..^1].TrimEnd();
        }

        return result;
    }

    private static int Count(string text, char c) => text.AsSpan().Count(c);

    [GeneratedRegex(@"\s+(?:AND|OR)\s+", RegexOptions.CultureInvariant)]
    private static partial Regex OperatorRegex();
}

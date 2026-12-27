using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Sboms;

public sealed class PurlDetailTests
{
    private static readonly Purl Id = new("pkg:nuget/Example@1.0.0");

    // the same purl comes with its licenses in any order, repeated and with or without an url
    [Fact]
    public void Same_licenses_give_an_equal_detail_that_shares_one_list()
    {
        PurlDetail one = PurlDetail.Create(Id, [ById("MIT"), ByName("Custom"), ByExpression("MIT OR Zlib"),]);
        PurlDetail two = PurlDetail.Create(
            new Purl("pkg:nuget/Example@1.0.0"),
            [
                ByExpression("MIT OR Zlib"),
                ByName("Custom"),
                ById("MIT"),
                License.FromIdOrName("MIT", "MIT License", new Uri("https://example.com/mit"))!,
            ]
        );

        Assert.Equal(one, two);
        Assert.Equal(one.GetHashCode(), two.GetHashCode());
        Assert.Same(one.Licenses, two.Licenses);
    }

    [Fact]
    public void Licenses_are_expressions_then_ids_then_names()
    {
        PurlDetail detail = PurlDetail.Create(
            Id,
            [ByName("Custom"), ById("Zlib"), ById("Apache-2.0"), ByExpression("MIT OR Zlib"),]
        );

        Assert.Equal(
            ["MIT OR Zlib", "Apache-2.0", "Zlib", "Custom",],
            detail.Licenses.Select(x => x.Expression ?? x.Id ?? x.Name)
        );
    }

    // an unchanged detail keeps its stored instance, a changed one must not
    [Fact]
    public void Other_licenses_or_another_purl_are_another_detail()
    {
        PurlDetail detail = PurlDetail.Create(Id, [ById("MIT"),]);

        Assert.NotEqual(detail, PurlDetail.Create(Id, [ById("Zlib"),]));
        // the same text, but a name
        Assert.NotEqual(detail, PurlDetail.Create(Id, [ByName("MIT"),]));
        Assert.NotEqual(detail, PurlDetail.Create(Id, []));
        Assert.NotEqual(detail, PurlDetail.Create(new Purl("pkg:nuget/Other@1.0.0"), [ById("MIT"),]));
    }

    private static License ById(string id) => License.FromIdOrName(id, null, null)!;

    private static License ByName(string name) => License.FromIdOrName(null, name, null)!;

    private static License ByExpression(string expression) => License.FromExpression(expression)!;
}
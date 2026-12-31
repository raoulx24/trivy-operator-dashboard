using TrivyOperator.Dashboard.Application.Shared.Queries.Mappers;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;

namespace TrivyOperator.Dashboard.Application.Tests.Shared.Queries.Mappers;

public sealed class LicenseLabelsTests
{
    [Theory]
    [InlineData("MIT", "MIT")]
    [InlineData("MIT AND Apache-2.0", "MIT|Apache-2.0")]
    [InlineData("(MIT OR GPL-2.0-only) AND BSD-3-Clause", "MIT|GPL-2.0-only|BSD-3-Clause")]
    [InlineData("MIT OR MIT", "MIT")]
    // an exception belongs to its license
    [InlineData("GPL-2.0-only WITH Classpath-exception-2.0 OR MIT", "GPL-2.0-only WITH Classpath-exception-2.0|MIT")]
    // parentheses inside a name are part of it
    [InlineData("BSD (3 clause) AND MIT", "BSD (3 clause)|MIT")]
    // plain words, not operators
    [InlineData("Free for research and teaching", "Free for research and teaching")]
    public void Expression_and_name_are_split_into_licenses(string text, string expected)
    {
        string[] labels = expected.Split('|');

        Assert.Equal(labels, License.FromExpression(text)!.ToLabels());
        Assert.Equal(labels, License.FromIdOrName(null, text, null)!.ToLabels());
    }

    [Fact]
    public void Id_is_shown_before_the_name() =>
        Assert.Equal(["MIT",], License.FromIdOrName("MIT", "The MIT License", null)!.ToLabels());

    [Fact]
    public void Each_license_of_a_package_is_listed_once() => Assert.Equal(
        ["MIT", "Apache-2.0",],
        new[]
        {
            License.FromIdOrName("MIT", null, null)!, License.FromExpression("MIT OR Apache-2.0")!,
        }.ToLabels()
    );

    [Theory]
    [InlineData("mit", "MIT")]
    [InlineData("GPL-2.0+", "GPL-2.0+")]
    [InlineData("apache-2.0+", "Apache-2.0+")]
    [InlineData("made_up license/1.0", "LicenseRef-made-up-license-1.0")]
    [InlineData("LicenseRef-made-up", "LicenseRef-made-up")]
    public void Id_in_an_spdx_expression_is_of_the_list_or_a_reference(string id, string expected) =>
        Assert.Equal(expected, new[] { License.FromIdOrName(id, null, null)!, }.ToSpdxExpression());

    // an SPDX expression takes only ids and expressions; free names would make it invalid
    [Fact]
    public void Spdx_expression_joins_ids_and_expressions()
    {
        License id = License.FromIdOrName("MIT", null, null)!;
        License expression = License.FromExpression("Apache-2.0 OR GPL-2.0-only")!;
        License name = License.FromIdOrName(null, "made-up license", null)!;

        Assert.Equal("MIT AND (Apache-2.0 OR GPL-2.0-only)", new[] { id, expression, name, id, }.ToSpdxExpression());
        Assert.Equal("Apache-2.0 OR GPL-2.0-only", new[] { expression, }.ToSpdxExpression());
        Assert.Null(new[] { name, }.ToSpdxExpression());
        Assert.Null(Array.Empty<License>().ToSpdxExpression());
    }
}
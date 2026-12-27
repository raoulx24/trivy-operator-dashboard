using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.WebSecurity;

public sealed class PublicAddressTests
{
    [Theory]
    [InlineData("https://trivy.example.com", "https://trivy.example.com", "https://trivy.example.com:443", "")]
    [InlineData("https://trivy.example.com/", "https://trivy.example.com", "https://trivy.example.com:443", "")]
    [InlineData(
        " https://example.com:8443/my-path/ ",
        "https://example.com:8443/my-path",
        "https://example.com:8443",
        "/my-path"
    )]
    public void Address_is_split(string value, string baseUrl, string origin, string pathBase)
    {
        PublicAddress address = PublicAddress.Parse(value, true);

        Assert.Equal(baseUrl, address.BaseUrl);
        Assert.Equal(origin, address.Origin);
        Assert.Equal(pathBase, address.PathBase.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Missing_address_is_none(string? value) =>
        Assert.Equal(PublicAddress.None, PublicAddress.Parse(value, true));

    [Theory]
    [InlineData("trivy.example.com")]
    [InlineData("/my-path")]
    [InlineData("ftp://trivy.example.com")]
    [InlineData("https://trivy.example.com?a=b")]
    [InlineData("https://trivy.example.com#a")]
    [InlineData("https://user:password@trivy.example.com")]
    public void Invalid_address_is_refused(string value) =>
        Assert.Throws<InvalidOperationException>(() => PublicAddress.Parse(value, false));

    [Fact]
    public void Http_is_refused_only_when_https_is_required()
    {
        Assert.Throws<InvalidOperationException>(() => PublicAddress.Parse("http://trivy.example.com", true));
        Assert.Equal("http://trivy.example.com:80", PublicAddress.Parse("http://trivy.example.com", false).Origin);
    }
}
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.WebSecurity;

public sealed class AllowedOriginsPolicyTests
{
    private readonly AllowedOriginsPolicy policy = new(["https://trivy.example.com", "http://dev.example.com:4200/",]);

    [Theory]
    [InlineData("https://trivy.example.com")]
    // the default port, written or not
    [InlineData("https://trivy.example.com:443")]
    [InlineData("HTTPS://Trivy.Example.com")]
    [InlineData("http://dev.example.com:4200")]
    public void Configured_origin_is_allowed(string origin) => Assert.True(policy.IsAllowed(origin));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    // a sandboxed frame or a local file
    [InlineData("null")]
    [InlineData("http://trivy.example.com")]
    [InlineData("https://trivy.example.com:8443")]
    [InlineData("https://evil.trivy.example.com")]
    [InlineData("https://trivy.example.com.evil.io")]
    [InlineData("https://trivy.example.com@evil.io")]
    [InlineData("https://trivy.example.com/path")]
    [InlineData("*")]
    public void Other_origin_is_refused(string? origin) => Assert.False(policy.IsAllowed(origin));

    [Fact]
    public void Without_configured_origins_nothing_is_allowed() =>
        Assert.False(new AllowedOriginsPolicy([]).IsAllowed("https://trivy.example.com"));

    [Theory]
    [InlineData("*")]
    [InlineData("trivy.example.com")]
    [InlineData("https://*.example.com")]
    [InlineData("https://trivy.example.com/path")]
    [InlineData("ftp://trivy.example.com")]
    public void Invalid_setting_stops_the_app(string origin) =>
        Assert.Throws<InvalidOperationException>(() => new AllowedOriginsPolicy([origin,]));
}
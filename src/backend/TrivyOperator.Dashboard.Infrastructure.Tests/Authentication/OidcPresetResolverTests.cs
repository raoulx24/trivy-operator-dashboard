using TrivyOperator.Dashboard.Application.Authentication.Options;
using TrivyOperator.Dashboard.Infrastructure.Authentication;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Authentication;

public sealed class OidcPresetResolverTests
{
    [Theory]
    [InlineData("Generic", "preferred_username", "roles", "groups", true)]
    [InlineData("Keycloak", "preferred_username", "roles", "groups", true)]
    [InlineData("Entra", "preferred_username", "roles", "groups", false)]
    [InlineData("Adfs", "upn", "role", "group", false)]
    // as it can come from an environment variable
    [InlineData(" adfs ", "upn", "role", "group", false)]
    [InlineData("", "preferred_username", "roles", "groups", true)]
    public void Preset_gives_the_claims(string preset, string name, string role, string groups, bool userInfo) =>
        Assert.Equal(
            new OidcClaimSettings(name, role, groups, userInfo),
            OidcPresetResolver.Resolve(new OidcOptions { Preset = preset, })
        );

    [Fact]
    public void Settings_win_over_the_preset_and_blank_ones_do_not_count()
    {
        OidcOptions options = new()
        {
            Preset = "Adfs",
            NameClaimType = " email ",
            RoleClaimType = " ",
            GetClaimsFromUserInfoEndpoint = true,
        };

        Assert.Equal(new OidcClaimSettings("email", "role", "group", true), OidcPresetResolver.Resolve(options));
    }

    [Fact]
    public void Unknown_preset_is_refused_with_the_known_ones()
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            OidcPresetResolver.Resolve(new OidcOptions { Preset = "Okta", })
        );

        Assert.Contains("'Okta'", error.Message);
        Assert.Contains("Keycloak", error.Message);
    }

    // without this scope AD FS leaves the claims out of the token
    [Theory]
    [InlineData("ADFS", "allatclaims")]
    [InlineData("Entra", "")]
    [InlineData(null, "")]
    public void Only_adfs_needs_one_more_scope(string? preset, string expected) =>
        Assert.Equal(expected, string.Join(' ', OidcPresetResolver.GetPresetScopes(preset)));
}
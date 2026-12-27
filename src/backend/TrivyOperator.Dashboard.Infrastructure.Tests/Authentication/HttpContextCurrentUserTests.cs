using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TrivyOperator.Dashboard.Infrastructure.Authentication;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Authentication;

public sealed class HttpContextCurrentUserTests
{
    private readonly DefaultHttpContext http = new();

    [Fact]
    public void Signed_in_user_is_read_from_the_configured_claims()
    {
        SignIn(
            ("upn", "ana@example.com"), ("name", "Ana"), ("sub", "42"),
            ("role", "admin"), ("role", "admin"), ("role", "reader"),
            ("group", "team-a"), ("roles", "not this one")
        );

        HttpContextCurrentUser user = User();

        Assert.True(user.IsAuthenticated);
        Assert.Equal(("42", "ana@example.com", "Ana"), (user.Id, user.Name, user.DisplayName));
        Assert.Equal(["admin", "reader",], user.Roles);
        Assert.Equal(["team-a",], user.Groups);
    }

    // claims without a sign-in prove nothing
    [Fact]
    public void Claims_of_somebody_not_signed_in_do_not_count()
    {
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "42"), new Claim("role", "admin"),]));

        AssertNobody(User());
    }

    [Fact]
    public void Outside_a_request_there_is_nobody() => AssertNobody(User(false));

    [Fact]
    public void Groups_are_empty_when_no_claim_is_configured()
    {
        SignIn(("sub", "42"), ("group", "team-a"));

        Assert.Empty(
            new HttpContextCurrentUser(
                new HttpContextAccessor { HttpContext = http, },
                new OidcClaimSettings("upn", "role", null, false)
            ).Groups
        );
    }

    // in Entra "sub" is another one for each app, "oid" is the user
    [Theory]
    [InlineData("oid-1", "sub-1", "ana", "ana (oid-1)")]
    [InlineData(null, "sub-1", "ana", "ana (sub-1)")]
    [InlineData(null, null, "ana", "ana")]
    [InlineData(null, "sub-1", null, "(no name) (sub-1)")]
    public void Description_has_the_name_and_the_id(string? oid, string? sub, string? name, string expected)
    {
        SignIn(
            [
                .. new[] { ("oid", oid), ("sub", sub), ("upn", name), }.Where(x => x.Item2 is not null)
                    .Select(x => (x.Item1, x.Item2!)),
            ]
        );

        Assert.Equal(expected, AuthenticatedUserDescriber.Describe(http.User));
    }

    [Fact]
    public void Nobody_has_no_description()
    {
        Assert.Null(AuthenticatedUserDescriber.Describe(null));
        Assert.Null(AuthenticatedUserDescriber.Describe(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    private static void AssertNobody(HttpContextCurrentUser user)
    {
        Assert.False(user.IsAuthenticated);
        Assert.Equal((null, null, null), (user.Id, user.Name, user.DisplayName));
        Assert.Empty(user.Roles);
        Assert.Empty(user.Groups);
    }

    private HttpContextCurrentUser User(bool inRequest = true) => new(
        new HttpContextAccessor { HttpContext = inRequest ? http : null, },
        new OidcClaimSettings("upn", "role", "group", false)
    );

    private void SignIn(params (string Type, string Value)[] claims) =>
        http.User = new ClaimsPrincipal(
            new ClaimsIdentity(claims.Select(x => new Claim(x.Type, x.Value)), "test", "upn", "role")
        );
}
using System.Net;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Services;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ImageUpdates.Services;

// the answer of a registry to a request without a token: where to get one
public sealed class WwwAuthenticateChallengeTests
{
    // the comma inside the scope does not end it
    [Fact]
    public void Bearer_challenge_is_read()
    {
        WwwAuthenticateChallenge? challenge = Parse(
            "Bearer realm=\"https://auth.example.com/token\",service=\"registry.example.com\"," +
            "scope=\"repository:team/app:pull,push\""
        );

        Assert.Equal(
            new WwwAuthenticateChallenge(
                "Bearer",
                "https://auth.example.com/token",
                "registry.example.com",
                "repository:team/app:pull,push"
            ),
            challenge
        );
        Assert.True(challenge!.IsBearer);
        Assert.False(challenge.IsBasic);
    }

    [Theory]
    [InlineData("""bearer Realm="r" , SERVICE="s" """, "r", "s")]
    [InlineData("Bearer realm=r,service=s", "r", "s")]
    [InlineData("""Bearer service="s" """, null, "s")]
    [InlineData("""Bearer realm="",service="s" """, "", "s")]
    [InlineData("Bearer", null, null)]
    [InlineData("Bearer made-up", null, null)]
    public void Other_ways_to_write_it_are_read(string header, string? realm, string? service)
    {
        WwwAuthenticateChallenge challenge = Parse(header)!;

        Assert.True(challenge.IsBearer);
        Assert.Equal((realm, service, null), (challenge.Realm, challenge.Service, challenge.Scope));
    }

    [Fact]
    public void Bearer_is_preferred_and_basic_is_enough()
    {
        Assert.True(Parse("Basic realm=\"b\"", "Bearer realm=\"t\"")!.IsBearer);

        WwwAuthenticateChallenge basic = Parse("Negotiate", "Basic realm=\"b\"")!;
        Assert.True(basic.IsBasic);
        Assert.Equal("b", basic.Realm);
    }

    [Fact]
    public void Unknown_or_missing_challenge_gives_nothing()
    {
        Assert.Null(Parse("Negotiate"));
        Assert.Null(Parse());
    }

    private static WwwAuthenticateChallenge? Parse(params string[] headers)
    {
        using HttpResponseMessage response = new(HttpStatusCode.Unauthorized);
        foreach (string header in headers)
        {
            Assert.True(response.Headers.TryAddWithoutValidation("WWW-Authenticate", header.Trim()));
        }

        bool found = WwwAuthenticateChallenge.TryParse(response, out WwwAuthenticateChallenge? challenge);
        Assert.Equal(found, challenge is not null);

        return challenge;
    }
}
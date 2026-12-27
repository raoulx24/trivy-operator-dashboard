using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using TrivyOperator.Dashboard.Infrastructure.Authentication;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Authentication;

// a script cannot follow a redirect to the sign-in page, so it must get a 401
public sealed class AuthenticationRequestClassifierTests
{
    [Theory]
    [InlineData("/api/alerts", true)]
    [InlineData("/API/alerts", true)]
    [InlineData("/api", true)]
    [InlineData("/", false)]
    [InlineData("/vulnerability-reports", false)]
    // a page whose name only starts the same
    [InlineData("/apiary", false)]
    public void Path_of_the_api_is_not_interactive(string path, bool expected)
    {
        DefaultHttpContext context = new();
        context.Request.Path = path;

        Assert.Equal(expected, AuthenticationRequestClassifier.IsNonInteractive(context));
    }

    [Fact]
    public void Hubs_and_api_controllers_are_not_interactive_wherever_they_are()
    {
        Assert.True(AuthenticationRequestClassifier.IsNonInteractive(At(new HubMetadata(typeof(Hub)))));
        Assert.True(AuthenticationRequestClassifier.IsNonInteractive(At(new ApiControllerAttribute())));
        Assert.False(AuthenticationRequestClassifier.IsNonInteractive(At(new object())));
    }

    private static DefaultHttpContext At(object metadata)
    {
        DefaultHttpContext context = new();
        context.Request.Path = "/somewhere";
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(metadata), "made-up"));

        return context;
    }
}
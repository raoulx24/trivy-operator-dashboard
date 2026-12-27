using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Authentication;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Authentication;

public sealed class SessionCookieEventsTests
{
    private static readonly AuthenticationScheme Scheme = new("cookie", null, typeof(CookieAuthenticationHandler));

    private readonly SessionCookieEvents events = new(NullLogger<SessionCookieEvents>.Instance);
    private readonly DefaultHttpContext http = new();
    private readonly CookieAuthenticationOptions options = new();

    // without this moment the session would have no absolute limit (see InMemoryTicketStoreTests)
    [Fact]
    public async Task Sign_in_records_its_moment()
    {
        CookieSigningInContext context = new(
            http,
            Scheme,
            options,
            new ClaimsPrincipal(new ClaimsIdentity("test")),
            new AuthenticationProperties(),
            new CookieOptions()
        );
        DateTimeOffset before = DateTimeOffset.UtcNow;

        await events.SigningIn(context);

        string? value = context.Properties.Items[InMemoryTicketStore.SignInTimeKey];
        Assert.InRange(
            DateTimeOffset.ParseExact(value!, "O", CultureInfo.InvariantCulture),
            before,
            DateTimeOffset.UtcNow
        );
    }

    [Fact]
    public async Task Missing_session_or_right_is_a_status_and_not_a_redirect()
    {
        RedirectContext<CookieAuthenticationOptions> context =
            new(http, Scheme, options, new AuthenticationProperties(), "/Account/Login");

        await events.RedirectToLogin(context);
        Assert.Equal(StatusCodes.Status401Unauthorized, http.Response.StatusCode);

        await events.RedirectToAccessDenied(context);
        Assert.Equal(StatusCodes.Status403Forbidden, http.Response.StatusCode);
        Assert.Empty(http.Response.Headers.Location.ToString());
    }
}
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Security.Claims;
using TrivyOperator.Dashboard.Application.Authentication.Options;
using TrivyOperator.Dashboard.Infrastructure.Authentication;
using AuthenticationOptions = TrivyOperator.Dashboard.Application.Authentication.Options.AuthenticationOptions;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Authentication;

// sessions of at most 12 hours; the times are given in hours from now, far enough from the limits
public sealed class InMemoryTicketStoreTests : IDisposable
{
    private const string Scheme = "cookies";

    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;

    private readonly InMemoryTicketStore store = new(
        Options.Create(new AuthenticationOptions { Session = new SessionOptions { AbsoluteTimeoutHours = 12, }, }),
        NullLogger<InMemoryTicketStore>.Instance
    );

    public void Dispose() => store.Dispose();

    [Fact]
    public async Task Active_session_is_found()
    {
        AuthenticationTicket ticket = Ticket(-1, 1);

        string key = await store.StoreAsync(ticket);

        Assert.Same(ticket, await store.RetrieveAsync(key));
    }

    // the key is all that is in the cookie: 256 random bits
    [Fact]
    public async Task Keys_cannot_be_guessed()
    {
        string one = await store.StoreAsync(Ticket(-1, 1));
        string two = await store.StoreAsync(Ticket(-1, 1));

        Assert.NotEqual(one, two);
        Assert.Equal(43, one.Length);
    }

    [Fact]
    public async Task Unknown_key_is_signed_out() => Assert.Null(await store.RetrieveAsync("unknown"));

    // a copied cookie is worth nothing after the sign-out
    [Fact]
    public async Task Signed_out_session_is_gone()
    {
        string key = await store.StoreAsync(Ticket(-1, 1));

        await store.RemoveAsync(key);

        Assert.Null(await store.RetrieveAsync(key));
    }

    // a request that was running during the sign-out renews the session at its end
    [Fact]
    public async Task Signed_out_session_does_not_come_back()
    {
        string key = await store.StoreAsync(Ticket(-1, 1));
        await store.RemoveAsync(key);

        await store.RenewAsync(key, Ticket(-1, 1));

        Assert.Null(await store.RetrieveAsync(key));
    }

    // with the real cookie handler: the browser still has the cookie of the session that is gone, and the handler must
    // not renew that one, or nobody could sign in again
    [Fact]
    public async Task User_with_the_cookie_of_a_gone_session_can_sign_in_again()
    {
        ServiceCollection services = new();
        services.AddLogging();
        // the keys in memory, not in the profile of the user
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddAuthentication(Scheme)
            .AddCookie(
                Scheme,
                x =>
                {
                    x.SessionStore = store;
                    x.Events.OnSigningIn = context =>
                    {
                        context.Properties.Items[InMemoryTicketStore.SignInTimeKey] =
                            now.ToString("O", CultureInfo.InvariantCulture);

                        return Task.CompletedTask;
                    };
                }
            );
        await using ServiceProvider provider = services.BuildServiceProvider();

        string oldCookie = await SignIn(null);
        Assert.True(await IsSignedIn(oldCookie));
        await Request(oldCookie).SignOutAsync(Scheme);
        Assert.False(await IsSignedIn(oldCookie));

        string newCookie = await SignIn(oldCookie);
        Assert.True(await IsSignedIn(newCookie));
        Assert.False(await IsSignedIn(oldCookie));

        DefaultHttpContext Request(string? cookie)
        {
            // a scope per request, as in the app: the handler remembers the cookie of its request
            DefaultHttpContext context = new() { RequestServices = provider.CreateScope().ServiceProvider, };
            context.Request.Headers.Cookie = cookie;

            return context;
        }

        async Task<string> SignIn(string? cookie)
        {
            DefaultHttpContext context = Request(cookie);
            await context.SignInAsync(Scheme, new ClaimsPrincipal(new ClaimsIdentity("test")));

            return context.Response.Headers.SetCookie.ToString().Split(';')[0];
        }

        async Task<bool> IsSignedIn(string cookie) => (await Request(cookie).AuthenticateAsync(Scheme)).Succeeded;
    }

    [Theory]
    // idle for too long
    [InlineData(-2.0, -1.0)]
    // active, but signed in too long ago
    [InlineData(-13.0, 1.0)]
    // not created by our sign-in: no session rather than one without a limit
    [InlineData(null, 1.0)]
    [InlineData(-1.0, null)]
    public async Task Session_past_a_limit_or_without_one_is_signed_out(double? signedIn, double? idleUntil)
    {
        string key = await store.StoreAsync(Ticket(signedIn, idleUntil));

        Assert.Null(await store.RetrieveAsync(key));
    }

    // the hub connections close at this moment too
    [Theory]
    [InlineData(-1, 1, 1)]
    [InlineData(-11.5, 1, 0.5)]
    public async Task Session_ends_at_the_earlier_limit(double signedIn, double idleUntil, double expected)
    {
        AuthenticationTicket ticket = Ticket(signedIn, idleUntil);

        await store.StoreAsync(ticket);

        Assert.Equal(now.AddHours(expected), ticket.Properties.ExpiresUtc!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Renewing_never_passes_the_absolute_limit()
    {
        string key = await store.StoreAsync(Ticket(-11.5, 0.2));

        await store.RenewAsync(key, Ticket(-11.5, 1));

        AuthenticationTicket? renewed = await store.RetrieveAsync(key);
        Assert.NotNull(renewed);
        Assert.Equal(now.AddHours(0.5), renewed.Properties.ExpiresUtc!.Value, TimeSpan.FromSeconds(1));
    }

    private AuthenticationTicket Ticket(double? signedIn, double? idleUntil)
    {
        AuthenticationProperties properties = new();

        // before Items: the setter of ExpiresUtc drops the fractions of a second
        if (idleUntil is { } until)
        {
            properties.ExpiresUtc = now.AddHours(until);
        }

        if (signedIn is { } since)
        {
            properties.Items[InMemoryTicketStore.SignInTimeKey] =
                now.AddHours(since).ToString("O", CultureInfo.InvariantCulture);
        }

        return new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("test")), properties, "test");
    }
}
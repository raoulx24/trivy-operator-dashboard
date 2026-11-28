using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using AuthenticationOptions = TrivyOperator.Dashboard.Application.Authentication.Options.AuthenticationOptions;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// server-side sessions: the cookie carries only a random key (256 bits); the ticket (claims + id token) stays here.
// Logout removes it, so a copied cookie is dead afterwards.
// Its own MemoryCache, not shared with the app caches (their size limits and expirations do not apply here):
// sliding = idle timeout, absolute = sign-in time + absolute timeout. Expired entries are cleaned up lazily (on the
// next cache access, at most once a minute), so the "session expired" audit lines can come late
public sealed class InMemoryTicketStore : ITicketStore, IDisposable
{
    // stamped by SessionCookieEvents at sign-in; the cookie handler's IssuedUtc moves with every sliding renewal
    public const string SignInTimeKey = "tod.signin_utc";

    private readonly MemoryCache cache = new(new MemoryCacheOptions());
    private readonly TimeSpan idleTimeout;
    private readonly TimeSpan absoluteTimeout;
    private readonly ILogger<InMemoryTicketStore> logger;

    public InMemoryTicketStore(IOptions<AuthenticationOptions> options, ILogger<InMemoryTicketStore> logger)
    {
        idleTimeout = TimeSpan.FromMinutes(options.Value.Session.IdleTimeoutMinutes);
        absoluteTimeout = TimeSpan.FromHours(options.Value.Session.AbsoluteTimeoutHours);
        this.logger = logger;
    }

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        string key = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        Set(key, ticket);

        return Task.FromResult(key);
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        Set(key, ticket);

        return Task.CompletedTask;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key) =>
        Task.FromResult(cache.TryGetValue(key, out AuthenticationTicket? ticket) ? ticket : null);

    public Task RemoveAsync(string key)
    {
        cache.Remove(key);

        return Task.CompletedTask;
    }

    public void Dispose() => cache.Dispose();

    public static DateTimeOffset? GetSignInTime(AuthenticationProperties properties) =>
        properties.Items.TryGetValue(SignInTimeKey, out string? value) &&
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset signIn)
            ? signIn
            : null;

    private void Set(string key, AuthenticationTicket ticket)
    {
        DateTimeOffset absoluteExpiration =
            (GetSignInTime(ticket.Properties) ?? DateTimeOffset.UtcNow).Add(absoluteTimeout);

        MemoryCacheEntryOptions entryOptions = new()
        {
            SlidingExpiration = idleTimeout,
            AbsoluteExpiration = absoluteExpiration,
        };
        entryOptions.RegisterPostEvictionCallback(OnEvicted);

        cache.Set(key, ticket, entryOptions);
    }

    // Removed (logout) and Replaced (renewal) are not expiries; the sign-out has its own audit line
    private void OnEvicted(object key, object? value, EvictionReason reason, object? state)
    {
        if (reason != EvictionReason.Expired || value is not AuthenticationTicket ticket)
        {
            return;
        }

        DateTimeOffset? signIn = GetSignInTime(ticket.Properties);
        string timeout = signIn is not null && DateTimeOffset.UtcNow >= signIn.Value.Add(absoluteTimeout)
            ? "absolute"
            : "idle";

        logger.LogInformation(
            "Audit: session expired ({Timeout} timeout) - {AuthenticatedUser}",
            timeout,
            AuthenticatedUserDescriber.Describe(ticket.Principal));
    }
}

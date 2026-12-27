using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Security.Cryptography;
using AuthenticationOptions = TrivyOperator.Dashboard.Application.Authentication.Options.AuthenticationOptions;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// server-side sessions: the cookie carries only a random key (256 bits); the ticket (claims + id token) stays here.
// Logout removes it, so a copied cookie is dead afterwards.
// The one place where a session expires, and where that is audited:
// - the deadline is the earlier of the ticket's ExpiresUtc (idle: set and slid by the cookie handler, which renews it
//   once more than half of the idle timeout has passed) and sign-in time + absolute timeout; written back as the
//   ticket's ExpiresUtc, so the cookie handler, SignalR and this store all use the same moment
// - a request after the deadline: RetrieveAsync logs the expiry and returns nothing (the request is challenged). It
//   decides before the cookie handler does: the handler would remove an expired ticket itself, silently
// - nobody comes back: the cache entry expires at the same deadline and is evicted lazily (on a later cache access,
//   at most once a minute), so that audit line can come late
// Its own MemoryCache, not shared with the app caches (their size limits and expirations do not apply here)
public sealed class InMemoryTicketStore : ITicketStore, IDisposable
{
    // stamped by SessionCookieEvents at sign-in; the cookie handler's IssuedUtc moves with every sliding renewal
    public const string SignInTimeKey = "tod.signin_utc";

    // the cookie handler checks the same ExpiresUtc a moment after RetrieveAsync; deciding slightly early here keeps
    // the expiry (and its audit line) on this side
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromSeconds(1);
    private readonly TimeSpan absoluteTimeout;

    private readonly MemoryCache cache = new(new MemoryCacheOptions());
    private readonly Lock changeLock = new();
    private readonly ILogger<InMemoryTicketStore> logger;

    public InMemoryTicketStore(IOptions<AuthenticationOptions> options, ILogger<InMemoryTicketStore> logger)
    {
        absoluteTimeout = TimeSpan.FromHours(options.Value.Session.AbsoluteTimeoutHours);
        this.logger = logger;
    }

    public void Dispose() => cache.Dispose();

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        string key = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        Set(key, ticket);

        return Task.FromResult(key);
    }

    // only a session that still exists: a request that was running during the sign-out must not bring it back
    // (a new sign-in with the cookie of a session that is gone comes to StoreAsync, not here)
    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        lock (changeLock)
        {
            if (cache.TryGetValue(key, out _))
            {
                Set(key, ticket);
            }
        }

        return Task.CompletedTask;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!cache.TryGetValue(key, out AuthenticationTicket? ticket) || ticket is null)
        {
            return Task.FromResult<AuthenticationTicket?>(null);
        }

        Deadline? deadline = GetDeadline(ticket.Properties);

        if (deadline is not null && DateTimeOffset.UtcNow < deadline.Value.At - ExpiryMargin)
        {
            return Task.FromResult<AuthenticationTicket?>(ticket);
        }

        // parallel requests (e.g. the calls at app start) can all read the same expired ticket: only the one that still
        // finds it logs and removes it. A Removed eviction, which OnEvicted does not log again
        lock (changeLock)
        {
            if (cache.TryGetValue(key, out _))
            {
                LogExpired(ticket, deadline);
                cache.Remove(key);
            }
        }

        return Task.FromResult<AuthenticationTicket?>(null);
    }

    public Task RemoveAsync(string key)
    {
        lock (changeLock)
        {
            cache.Remove(key);
        }

        return Task.CompletedTask;
    }

    private static DateTimeOffset? GetSignInTime(AuthenticationProperties properties) =>
        properties.Items.TryGetValue(SignInTimeKey, out string? value) &&
        DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out DateTimeOffset signIn
        ) ? signIn : null;

    // null (fail closed: expired at once) when the ticket lacks the sign-in time or ExpiresUtc; neither happens with
    // a ticket from the cookie handler after SessionCookieEvents.SigningIn
    private Deadline? GetDeadline(AuthenticationProperties properties)
    {
        DateTimeOffset? signIn = GetSignInTime(properties);

        if (signIn is null || properties.ExpiresUtc is null)
        {
            return null;
        }

        DateTimeOffset idle = properties.ExpiresUtc.Value;
        DateTimeOffset absolute = signIn.Value.Add(absoluteTimeout);

        return absolute <= idle ? new Deadline(absolute, "absolute") : new Deadline(idle, "idle");
    }

    private void Set(string key, AuthenticationTicket ticket)
    {
        Deadline? deadline = GetDeadline(ticket.Properties);

        if (deadline is null)
        {
            // not stored: the next RetrieveAsync finds nothing and the request is challenged
            logger.LogWarning("Session not stored: the ticket has no sign-in time or expiry");
            return;
        }

        // the ticket carries the real deadline: SignalR (CloseOnAuthenticationExpiration) reads ExpiresUtc at connect,
        // so a hub connection closes at the absolute timeout too, not only at the idle one. Near the absolute deadline
        // the cookie handler then renews on every request (the remaining time is shorter than the elapsed); each
        // renewal is clamped here again
        ticket.Properties.ExpiresUtc = deadline.Value.At;

        MemoryCacheEntryOptions entryOptions = new()
        {
            AbsoluteExpiration = deadline.Value.At,
        };
        entryOptions.RegisterPostEvictionCallback(OnEvicted);

        cache.Set(key, ticket, entryOptions);
    }

    // Removed (logout, or expired in RetrieveAsync, which logs it) and Replaced (renewal) are not logged here; the
    // sign-out has its own audit line
    private void OnEvicted(object key, object? value, EvictionReason reason, object? state)
    {
        if (reason != EvictionReason.Expired || value is not AuthenticationTicket ticket)
        {
            return;
        }

        LogExpired(ticket, GetDeadline(ticket.Properties));
    }

    private void LogExpired(AuthenticationTicket ticket, Deadline? deadline) =>
        logger.LogInformation(
            "Audit: session expired ({Timeout} timeout) - {AuthenticatedUser}",
            deadline?.Timeout ?? "unknown",
            AuthenticatedUserDescriber.Describe(ticket.Principal)
        );

    private readonly record struct Deadline(DateTimeOffset At, string Timeout);
}

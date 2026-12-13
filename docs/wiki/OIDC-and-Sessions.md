# OIDC and Sessions

> **Applies to 2.0.** Authentication is new in 2.0; this page follows the code of that release.

> **TL;DR** The backend is the OIDC client. It runs the **authorization code flow with PKCE**, validates the id token, and keeps the user's ticket **in its own memory** under a random 256-bit key; the browser gets an encrypted cookie that holds only that key. Expiry (idle and absolute) is decided in one place, the session store, and audited there. Everything that makes it single-instance is deliberate: in-memory sessions and a per-pod key ring. The user side is in [Authentication](Authentication).

## The sign-in

```mermaid
sequenceDiagram
    participant B as Browser
    participant D as Dashboard
    participant P as Provider
    B->>D: page or API call, no session
    D-->>B: pages: redirect / API: 401
    B->>D: GET /auth/login?returnUrl
    D-->>B: redirect to the provider (code + PKCE)
    B->>P: sign in (or already signed in)
    P-->>B: back to /signin-oidc
    B->>D: callback
    D->>P: code for id token (+ userinfo)
    D-->>B: session cookie, back to the page
```

1. A request without a session: **pages** are redirected, **API calls and SignalR hubs get a 401**, because a redirect inside a `fetch` would end as an opaque cross-origin failure. The decision is by endpoint (API controllers and hubs), and by path for `/api` URLs that match no endpoint, so a new hub needs no change.
2. On a 401 the frontend navigates to `<base>auth/login?returnUrl=~/<page>`. Only **local** return URLs are accepted (no open redirect), resolved with the path base, so it works under an ingress path. A loop guard stops a second redirect within 30 seconds and shows a message instead.
3. `/auth/login` starts the challenge: authorization code flow with **PKCE**, as a **confidential client**. The scopes are `openid` plus the configured ones plus the preset's (ADFS adds `allatclaims`).
4. The provider sends the browser to `/signin-oidc`. The handler validates state, the correlation cookie, the nonce and the id token, exchanges the code, and (for presets that want it) reads the userinfo endpoint.
5. The session is created, the cookie is set, and the browser goes back to the page it asked for.

Claim names stay **as the provider sends them** (no mapping to the old long URIs). No access or refresh token is kept: the dashboard calls no other API. Only the **id token** is kept, in the session, for the provider's log out.

### Production and development differ on purpose

| | Production | Development |
|---|---|---|
| Browser to the ingress | HTTPS | Plain HTTP |
| Callback | `form_post`: the code stays out of the ingress access logs | Query string |
| Correlation and nonce cookies | `SameSite=None; Secure` (the callback is a cross-site POST) | `SameSite=Lax`, not secure (browsers reject `None` without `Secure`) |
| Session cookie | `__Host-tod-auth`, `Secure` | `tod-auth` |

The session cookie is always `HttpOnly`, `SameSite=Lax` (**not** `Strict`: that would drop it on the redirect chain back from the provider) and `Path=/`. The `__Host-` prefix requires `Secure`, `Path=/` and no `Domain`, so it works only over HTTPS, hence production only.

### The callback and the same-origin check

The same-origin middleware rejects cross-origin `POST`/`PUT`/`PATCH`/`DELETE` and WebSocket upgrades, with or without authentication. The production callback **is** a cross-site POST, so it has **one exception**: with authentication on, the POST to exactly the handler's callback path (`/signin-oidc`, whole path, case-insensitive, never a prefix). That endpoint has its own, stronger protection: state, the encrypted correlation cookie, the nonce and PKCE. A request is allowed when `Sec-Fetch-Site` is `same-origin`, or its `Origin` is the app's own (`publicBaseUrl`'s origin when set, else scheme and host after the forwarded headers) or in `cors.allowedOrigins`, or when it carries neither header (not a browser; with authentication on, a script still needs the cookie).

## The session store

The cookie handler delegates to an in-memory ticket store with its **own** memory cache (not the app's caches, so their size limits do not apply).

- **Key.** 32 random bytes, base64url. The cookie carries only this key, **encrypted** by ASP.NET Data Protection. A copied cookie works until the session ends; logging out deletes the session, so afterwards it is dead.
- **One deadline.** The deadline is the **earlier** of the idle expiry and *sign-in time + absolute timeout*. It is written back as the ticket's expiry, so the cookie handler, SignalR and the store all use the same moment. The sign-in time is stamped at sign-in; **a ticket without it is treated as expired** (fail closed).
- **Idle is sliding, with the ASP.NET rule:** the idle deadline is renewed only once more than half of it has passed. So an idle session ends between half and all of `idleTimeoutMinutes` after the last activity. Near the absolute deadline the remaining time is shorter than the elapsed time, so the handler renews on every request, and each renewal is clamped to the absolute deadline again.
- **Expiry is decided here, and audited here.** A request after the deadline gets nothing from the store (it is challenged), the store logs `Audit: session expired (idle|absolute timeout)` and removes it. It decides one second early, so the audit line is the store's, not the cookie handler's (which would remove an expired ticket silently). Parallel requests that read the same expired ticket produce one line.
- **Nobody comes back:** the cache entry expires at the deadline and is evicted lazily (on a later cache access, at most once a minute), so that audit line can come late.
- **SignalR.** A hub connection reads the expiry at connect time and closes when it passes: the session's real deadline, so it closes at the absolute timeout too. The client reconnects with the renewed cookie. An active user's connection also blips once at the original idle deadline.
- **Status codes instead of pages.** The cookie handler returns `401`/`403`, never a login or access-denied page.

### Why one replica

Three things are per pod: the **sessions** (memory), the **cookie encryption keys**, and the in-memory data of the rest of the app. The key ring is written to an `emptyDir` at `/data-protection-keys` (the root filesystem is read-only), so it survives a container restart but not a new pod; a new pod has new keys and every cookie becomes unreadable. With an empty `KeysPath` the keys stay in memory and the log warns that a restart signs everybody out. A folder that cannot be created stops the start. More replicas would need a shared key ring, a shared session store and sticky sessions or a backplane for SignalR, and the rest of the app has the same limits (see [Architecture](Architecture)).

## Sign-out

`GET /auth/logout` ends the local session, then the provider's, then returns to the app root. It is a `GET` so it can be typed; a cross-site log out (log out CSRF) is accepted as low risk. The id token is sent as `id_token_hint`, so the provider ends its session **without asking** (for example Keycloak's "log out?" page). With no hint (no session, after a restart) the handler sends the `client_id` instead, so Keycloak still accepts the `post_logout_redirect_uri`. A provider with no end-session endpoint: the local sign-out is all there is.

## Who am I: claims and the current user

- The presets set the **name claim** (`preferred_username`, or `upn` for ADFS), the **roles claim** (`roles`, or `role`), the **groups claim** and whether to call **userinfo**. See the table in [Authentication](Authentication#providers).
- Entra: app roles come in `roles`; `groups` becomes an **overage reference** beyond about 200 groups. ADFS: only what the issuance rules emit; its userinfo returns almost nothing (the subject). Keycloak: roles and groups need **mappers** (a flat, multivalued claim; by default they are nested in `realm_access`).
- The code reads the user through an `ICurrentUser` abstraction (never raw claims), registered as anonymous when authentication is off. That is where authorization will attach.
- `GET /api/auth/me` returns whether authentication is on, whether the caller is signed in, the sign-in name, the display name (the `name` claim, when sent) and the roles. **No id and no groups.** It works with authentication off.

## Failures and what is logged

- A failed sign-in (the user cancelled, a stale tab so the correlation failed, a provider error) is **logged with its details and shown as a plain "Sign-in failed" page**: the details can carry provider internals.
- Startup validation reports **all** problems together and stops the host before it serves anything. Messages start with "Authentication is enabled but misconfigured:".
- The audit lines are written by the cookie events (signed in, signed out) and the ticket store (expired). The user is also on every request log line, including the 401 and 403 ones.

## What is not covered

- **Authorization.** Roles are read and shown, not checked.
- **Several providers, or a picker.**
- **Token refresh or calls on behalf of the user.**
- **Provider-initiated (back-channel) logout:** a user disabled at the provider keeps access until a timeout.

## See also

- [Authentication](Authentication): setup, values, providers.
- [Security Model](Security-Model): the whole picture.
- [Watchers and Cache](Watchers-and-Cache): the other reasons for one replica.

*Read in the 2.0 code: the registration and its validation, the cookie and OIDC settings for both modes, the ticket store's deadline and expiry rules, the events, the request classifier, the same-origin exception, the login and logout endpoints, the presets, the current-user DTO, and the frontend redirect and loop guard. Not run by me: any sign-in (the production form-post path is tested by the maintainer with Entra ID). Untested: the ADFS `allatclaims` behaviour, and the Entra groups overage.*

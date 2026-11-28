# OIDC Authentication

Sign in with an OpenID Connect identity provider: Entra ID, ADFS (2016+), Keycloak, or any standard OIDC provider. The dashboard does the whole sign-in in the backend and keeps the user signed in with a cookie; the browser never sees a token. This is **authentication only**: once signed in, a user sees everything (authorization comes later).

## How it works

1. A user opens the dashboard. Without a session, the backend redirects the browser to the identity provider (authorization code flow with PKCE; the dashboard is a confidential client, with a client secret).
2. The user signs in at the provider (or is already signed in there: then nothing has to be typed), and the provider sends the browser back to `/signin-oidc`.
3. The backend validates the id token, creates a **session in memory** and sets a cookie that carries only the session key (encrypted, httpOnly).
4. Every request is checked against the session. When it ends (idle or absolute timeout, logout, restart of the dashboard), the next call gets a 401 and the page sends the browser to sign in again, back to the same page.

What needs no sign-in:

| Path | Why |
|---|---|
| `/healthz/live`, `/healthz/ready` | the kubelet probes |
| `/metrics` | Prometheus (on its own port in production) |
| `/swagger` | dev only (not served in production) |
| the JS/CSS bundles | no data in them; `index.html` itself needs a session |

An unauthenticated call to `/api/*` or a SignalR hub gets a **401** (not a redirect: a redirect inside an XHR would fail); a page is redirected to the provider.

> **Note: off by default, fail closed**  
> With `Authentication:Enabled` = false (the default), everything is anonymous, as before. Enabled but misconfigured (no authority, client id or secret, unknown preset, bad timeouts or `PublicBaseUrl`) stops the dashboard at startup; it never falls back to running unauthenticated. The Helm chart refuses to install in the same cases.

### Sessions

- Kept **in memory** (the dashboard is single instance). The cookie carries only a random session key; logout deletes the session, so a copied cookie is dead afterwards.
- **Idle timeout** (sliding, renewed by activity) and **absolute timeout** (from sign-in, activity does not extend it).
- A restart (new pod) drops all sessions: the next call is challenged again, and while the provider's own session is alive, the user comes back without typing anything (the page goes through the sign-in once).
- The SignalR connections close when the session expires and reconnect with the renewed cookie. SignalR only knows the expiry at connect time, so an active user's connection also blips once at the original idle deadline.
- Only the id token is kept (as `id_token_hint` for the provider's logout); no access or refresh tokens, the dashboard calls no other API. A user disabled at the provider keeps access until a timeout.

### Cookie encryption keys

The cookies are encrypted with the ASP.NET Data Protection key ring (XML files the dashboard writes and rotates itself). The Helm chart keeps it in an **emptyDir** at `/data-protection-keys`: the root filesystem is read-only, and with the single instance design the keys only have to outlive a container restart. A new pod gets new keys, and users sign in again.

> **Note: multi-instance**  
> More than one replica needs a shared key ring and a shared session store (and SignalR sticky sessions or a backplane). This is not supported; keep `replicaCount: 1`.

## Requirements

- **HTTPS at the browser.** The dashboard runs plain HTTP behind an ingress that terminates TLS; in production its cookies are always `Secure` (`__Host-` prefix), so the browser must talk HTTPS to the ingress.
- **A client registration** at the provider: a confidential client (client id + secret) with the authorization code flow, and these redirect URIs (see [Providers](#providers)):
  - `<public base url>/signin-oidc`
  - `<public base url>/signout-callback-oidc` (after logout)
- **The provider's discovery document over HTTPS** (`<authority>/.well-known/openid-configuration`), reachable from the dashboard pod.
- **The public address**: the backend builds the redirect URIs from the request, so the ingress must forward the scheme and host (`X-Forwarded-Proto`, `X-Forwarded-Host`; NGINX does), or set `PublicBaseUrl`. Under an ingress path, see [Under an ingress path](#under-an-ingress-path).
- **A single replica** (see above).

## Settings

In the `Authentication` section (environment variables: `AUTHENTICATION__<NAME>`, e.g. `AUTHENTICATION__OIDC__CLIENTID`).

| Setting | Default | Description |
|---|---|---|
| `Enabled` | `false` | turns authentication on |
| `Oidc:Preset` | `Generic` | `Generic`, `Entra`, `Adfs`, `Keycloak`: the defaults of the claim settings below (see [Providers](#providers)) |
| `Oidc:Authority` | empty | the issuer, e.g. `https://login.microsoftonline.com/<tenant>/v2.0` |
| `Oidc:ClientId` | empty | |
| `Oidc:ClientSecret` | empty | in Helm, from a secret |
| `Oidc:Scopes` | `openid profile email` | space delimited; `openid` is always added, the ADFS preset adds `allatclaims` |
| `Oidc:NameClaimType` | from the preset | the user name in the logs and in "who am I" |
| `Oidc:RoleClaimType` | from the preset | |
| `Oidc:GroupsClaimType` | from the preset | |
| `Oidc:GetClaimsFromUserInfoEndpoint` | from the preset | |
| `Oidc:RequireHttpsMetadata` | `true` | the discovery document must be HTTPS |
| `Session:IdleTimeoutMinutes` | `60` | sliding |
| `Session:AbsoluteTimeoutHours` | `12` | from sign-in; must not be shorter than the idle timeout |
| `DataProtection:KeysPath` | empty | the key ring folder (Helm: `/data-protection-keys`); created if missing, a failure stops the app. Empty: the ASP.NET default (in memory in the container, with a warning) |

Related top-level settings (they apply with authentication on or off):

| Setting | Env | Default | Description |
|---|---|---|---|
| `PublicBaseUrl` | `PUBLICBASEURL` | empty | the address the browser uses, e.g. `https://trivy.example.com` or `https://example.com/my-path`. Used for the redirect URIs, the dashboard's own origin and the path base. Empty: from the forwarded headers. https only in production |
| `ForwardedHeaders:KnownNetworks` | `FORWARDEDHEADERS__KNOWNNETWORKS` | empty | who may set `X-Forwarded-*`: comma delimited CIDRs, e.g. the ingress controller pods `10.244.0.0/16` |
| `ForwardedHeaders:KnownProxies` | `FORWARDEDHEADERS__KNOWNPROXIES` | empty | the same, as comma delimited IPs. Both empty: anybody (a warning is logged when authentication is on) |
| `Cors:AllowedOrigins` | `CORS__ALLOWEDORIGINS` | empty | origins allowed to call the API from another origin, comma delimited. Empty: none in production (the UI is same-origin), loopback origins otherwise (`ng serve`) |

> **Note: set the known networks**  
> With both lists empty, anyone who reaches the pod directly (from inside the cluster, past the ingress) can fake the client IP, scheme, host and path prefix. The client IP ends up in the audit logs, so with authentication on, set `KnownNetworks` to the ingress controller's pod CIDR.

## Providers

The flow is the same everywhere; the claims differ. The preset fills in the defaults, every value can be overridden. Claim names are used as the provider sends them.

| | Entra ID | ADFS | Keycloak |
|---|---|---|---|
| Authority | `https://login.microsoftonline.com/<tenant>/v2.0` | `https://<adfs>/adfs` | `https://<keycloak>/realms/<realm>` |
| Name claim | `preferred_username` | `upn` | `preferred_username` |
| Roles claim | `roles` (app roles) | `role` (issuance rules) | `roles` (needs a mapper) |
| Groups claim | `groups` | `group` (issuance rules) | `groups` (needs a mapper) |
| Userinfo endpoint | not called | not called | called |
| Extra scope | | `allatclaims` | |

For the authorization to come, **roles** are the portable choice (Entra app roles, Keycloak roles, ADFS rules), not groups.

### Entra ID

1. **App registrations > New registration**: platform **Web**, redirect URI `<public base url>/signin-oidc`; add `<public base url>/signout-callback-oidc` as a second redirect URI (and, for dev, `http://localhost:4200/signin-oidc` and `/signout-callback-oidc`).
2. **Certificates & secrets**: a client secret (note its expiry: an expired secret means nobody can sign in).
3. **App roles**: create the roles (allowed member types: users/groups), e.g. `Dashboard.Viewer`.
4. **Enterprise applications > (the app) > Properties**: **Assignment required = Yes**. Without it, anybody in the tenant can sign in (with no roles).
5. **Enterprise applications > (the app) > Users and groups**: assign groups (or users) to the roles.
6. Leave **Token configuration > groups claim** off: the token then carries only `roles`.

> **Note: groups and nesting**  
> Assigning a group to an app role covers its **direct members only**: members of nested groups do not get the role. Group assignment needs Entra ID P1/P2 (the free tier assigns users only). Role changes apply at the next sign-in.

### Keycloak

1. **Clients > Create client**: OpenID Connect, client id e.g. `trivy-dashboard`; **Client authentication = On** (confidential), **Standard flow** only.
2. **Valid redirect URIs**: `<public base url>/signin-oidc`; **Valid post logout redirect URIs**: `<public base url>/signout-callback-oidc`.
3. **Credentials**: the client secret.
4. **Client scopes > (the client's dedicated scope) > Add mapper**:
   - roles: **User Realm Role** (or **User Client Role**), token claim name `roles`, **Multivalued** on, **Add to ID token** on
   - groups (optional): **Group Membership**, token claim name `groups`, **Full group path** as you prefer, **Add to ID token** on

> **Note: Keycloak roles**  
> By default Keycloak puts the realm roles nested in `realm_access.roles`, which the dashboard does not read. The mapper above makes them a flat `roles` claim.

### ADFS

1. **Application groups > Add**: template **Server application accessing a web API**.
2. Server application: the redirect URIs `<public base url>/signin-oidc` and `<public base url>/signout-callback-oidc`; note the client identifier; **Generate a shared secret**.
3. Web API: the identifier = the client identifier of step 2; access control policy as needed; permitted scopes `openid`, `profile`, `email`, `allatclaims`.
4. Web API > **Issuance transform rules**: emit at least `upn`, and `role` (e.g. from AD groups with "Send group membership as a claim") for the roles.
5. Authority: `https://<adfs>/adfs`, preset `Adfs`.

> **Note: allatclaims**  
> ADFS puts the issuance rules' claims into the id token only when the client asks for the `allatclaims` scope; the `Adfs` preset adds it. Its userinfo endpoint returns almost nothing, so it is not called. To verify at the first ADFS test.

## Under an ingress path

When the dashboard is served under a path (`https://my-host/my-path/`, the ingress strips the path, see [tips and tricks](../tips-and-tricks.md#using-path-in-ingress)), the backend must know the path, or the redirect URIs and the return URLs point outside the dashboard. Either:

- the ingress sends `X-Forwarded-Prefix`; for NGINX: `nginx.ingress.kubernetes.io/x-forwarded-prefix: /my-path`
- or `PublicBaseUrl` carries the path: `https://my-host/my-path` (it wins over the header)

The redirect URIs to register are then `https://my-host/my-path/signin-oidc` and `.../signout-callback-oidc`.

## Samples

### Helm: Entra ID

```yaml
publicBaseUrl: "https://trivy.example.com"

forwardedHeaders:
  knownNetworks: "10.244.0.0/16"            # the ingress controller pods

authentication:
  enabled: true
  oidc:
    preset: Entra
    authority: "https://login.microsoftonline.com/<tenant-id>/v2.0"
    clientId: "<application-id>"
    existingSecret: "trivy-dashboard-oidc"  # a secret you create, see below
    existingSecretKey: "client-secret"
```

```bash
kubectl -n trivy-operator-dashboard create secret generic trivy-dashboard-oidc \
  --from-literal=client-secret='<the client secret>'
```

`authentication.oidc.clientSecret` also works (the chart stores it in its own secret), but then the secret is in your values file.

### Helm: Keycloak

```yaml
publicBaseUrl: "https://trivy.example.com"

authentication:
  enabled: true
  oidc:
    preset: Keycloak
    authority: "https://keycloak.example.com/realms/<realm>"
    clientId: "trivy-dashboard"
    existingSecret: "trivy-dashboard-oidc"
```

### Helm: ADFS

```yaml
publicBaseUrl: "https://trivy.example.com"

authentication:
  enabled: true
  oidc:
    preset: Adfs
    authority: "https://adfs.example.com/adfs"
    clientId: "<client identifier>"
    existingSecret: "trivy-dashboard-oidc"
```

### Local development

- Put the `Authentication` section in `appsettings.Development.json` (git ignored), with the dev client of your provider.
- Run the frontend with `npm start` (`ng serve`) and open `http://localhost:4200`: the dev proxy (`proxy.conf.js`) forwards `/api`, `/auth`, the OIDC callbacks, swagger and the hubs to the backend (`http://localhost:5032`), so everything is same-origin, as in production.
- Register `http://localhost:4200/signin-oidc` and `http://localhost:4200/signout-callback-oidc` at the provider.
- Out of production, the cookies are not `Secure` and the provider answers with `response_mode=query`, so plain HTTP works.

## Using it

- **Sign-in** happens by itself on the first visit, and again whenever the session ended.
- **Sign-out**: open `<public base url>/auth/logout`. It ends the session, then signs out at the provider (when it offers an end-session endpoint) and comes back to the dashboard, which starts a new sign-in. There is no logout button yet.
- **Who am I**: `GET /api/auth/me` returns `{ isAuthenticationEnabled, isAuthenticated, name, roles }` (no sign-in needed to call it). Not shown in the UI yet.
- **Audit**: `Audit: signed in`, `Audit: signed out` and `Audit: session expired (idle|absolute timeout)` log lines, with the user (name claim, and `oid` for Entra or `sub`). Every log line written during a request, and the request line itself, carry an `AuthenticatedUser` property.
- A sign-in that fails at the provider (cancelled, provider error, an old tab) ends on a plain "Sign-in failed" page; the reason is in the dashboard's log.
- If signing in again does not help (every call still 401, e.g. a misconfiguration), the page stops after one attempt and shows an error instead of looping.

## Security notes

These come with the feature and apply **with authentication on or off**: the state-changing endpoints (scans, rebuilds, watcher recreate, ...) must not be callable, and the API not readable, from another site a user happens to open.

- **CORS**: no cross-origin calls in production (unless `Cors:AllowedOrigins`).
- **Same-origin check**: POST/PUT/PATCH/DELETE and WebSocket upgrades from another origin get a 403. Calls without browser headers (curl, scripts) pass; with authentication on they need the session cookie anyway.
- **Security headers** on every response: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` + `Content-Security-Policy: frame-ancestors 'none'`, `Referrer-Policy: no-referrer`.
- **Cookies**: `HttpOnly`, `SameSite=Lax`, `Secure` with the `__Host-` prefix in production. The authorization code comes back as a form post in production, so it stays out of the ingress access logs.

## Limits

- **Authentication only**: every signed-in user sees and can do everything. `ICurrentUser` (id, name, roles, groups) is in place for the authorization to come.
- **One provider** at a time; no provider picker.
- **Single instance**: sessions and keys are per pod; a restart signs everybody out (usually silently through the provider's session).
- **No logout button** and no user name in the UI yet (`/auth/logout`, `/api/auth/me`).
- **Revocation**: a user disabled or removed at the provider keeps access until the idle or absolute timeout.
- **New tabs**: a link opened in a new tab (some exports, the history pages) shows a bare 401 if the session expired exactly then; it works again after the next sign-in.
- **Expiry audit lines can come late**: the in-memory sessions are cleaned up lazily (at most about a minute after the next activity).
- `requestedBy` (scan on demand) is still empty.
- Considered and set aside:
  - OpenIddict instead of the ASP.NET Core OIDC handler: the dashboard is only a client, with one provider and no downstream API calls; its extras would only add a dependency.
  - Keys from a secret: the key ring is a set of XML files the app rotates, not one key; it would have to be created and rotated by hand.
  - Redis/Valkey for sessions and keys: not needed with a single instance.
- Later: `private_key_jwt` (certificate instead of client secret), a full Content Security Policy, back-channel logout.

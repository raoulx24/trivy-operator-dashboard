# Authentication (OIDC)

The dashboard can require a sign-in with an OpenID Connect identity provider: Entra ID, ADFS (2016 or later), Keycloak, or any standard OIDC provider. The whole sign-in happens in the backend; the browser only holds a cookie, never a token.

> **Authentication only.** Once signed in, a user sees and can do everything. There is no authorization (roles are shown but not checked) yet. It is **off by default**: with it off, everything is anonymous.

## How it works

1. A user opens the dashboard. Without a session, the backend redirects the browser to the identity provider (authorization code flow with PKCE; the dashboard is a confidential client with a secret).
2. The user signs in there (or is already signed in, so nothing is typed), and the provider sends the browser back to `/signin-oidc`.
3. The backend validates the id token, creates a **session in memory** and sets an encrypted, HttpOnly cookie holding only the session key.
4. Every request is checked against the session. When it ends (idle or absolute timeout, logout, restart), the next call gets a `401`, and the page sends the browser to sign in again, back to the same page.

Not behind the sign-in: `/healthz/live` and `/healthz/ready` (probes), `/metrics`, and the JS/CSS bundles (they hold no data). An unauthenticated call to `/api/*` gets a `401`, not a redirect.

> **Fails closed.** Enabled but misconfigured (no authority, client id or secret, an unknown preset, bad timeouts or `publicBaseUrl`) stops the dashboard at startup. It never falls back to running without authentication. The Helm chart refuses to install without an authority, a client id, and a client secret (`clientSecret` or `existingSecret`).

## What you need

- **HTTPS in front.** The dashboard speaks plain HTTP behind an ingress that terminates TLS. In production its cookies are `Secure` (`__Host-` prefix), so the browser must reach the ingress over HTTPS.
- **A client registration** at the provider: a confidential client (client id and secret), authorization code flow, with these redirect URIs:
  - `<public base url>/signin-oidc`
  - `<public base url>/signout-callback-oidc`
- **The discovery document over HTTPS** (`<authority>/.well-known/openid-configuration`), reachable from the pod.
- **The public address.** The backend builds the redirect URIs itself. The ingress must forward `X-Forwarded-Proto` and `X-Forwarded-Host` (NGINX does), or you set `publicBaseUrl`.
- **A single replica.** Sessions and cookie keys are per pod.

## Helm values

```yaml
publicBaseUrl: "https://trivy.example.com"

forwardedHeaders:
  knownNetworks: "10.244.0.0/16"            # the ingress controller pods

authentication:
  enabled: true
  oidc:
    preset: Keycloak                        # Generic, Entra, Adfs or Keycloak
    authority: "https://keycloak.example.com/realms/<realm>"
    clientId: "trivy-dashboard"
    existingSecret: "trivy-dashboard-oidc"  # recommended
    existingSecretKey: "client-secret"
```

Create the secret first:

```sh
kubectl -n trivy-operator-dashboard create secret generic trivy-dashboard-oidc \
  --from-literal=client-secret='<the client secret>'
```

| Value | Description |
|---|---|
| `authentication.enabled` | turns authentication on |
| `oidc.preset` | `Generic`, `Entra`, `Adfs` or `Keycloak`: the defaults of the claim settings |
| `oidc.authority` | **required.** The issuer, for example `https://login.microsoftonline.com/<tenant>/v2.0` |
| `oidc.clientId` | **required** |
| `oidc.clientSecret` | stored in the chart's secret; ignored when `existingSecret` is set. Prefer `existingSecret`, so the secret is not in your values file |
| `oidc.existingSecret`, `existingSecretKey` | an existing secret with the client secret (default key `client-secret`) |
| `oidc.scopes` | space-separated (default `openid profile email`) |
| `oidc.nameClaimType`, `roleClaimType`, `groupsClaimType` | empty: from the preset |
| `oidc.getClaimsFromUserInfoEndpoint` | `""`, `"true"` or `"false"`; empty: from the preset |
| `oidc.requireHttpsMetadata` | the discovery document must be HTTPS (default `true`) |
| `session.idleTimeoutMinutes` | sliding timeout (default 60) |
| `session.absoluteTimeoutHours` | timeout from sign-in (default 12); must not be shorter than the idle timeout |

## Providers

The flow is identical; only the claims differ, and the preset fills their defaults.

| | Entra ID | ADFS | Keycloak |
|---|---|---|---|
| Authority | `https://login.microsoftonline.com/<tenant>/v2.0` | `https://<adfs>/adfs` | `https://<keycloak>/realms/<realm>` |
| Name claim | `preferred_username` | `upn` | `preferred_username` |
| Roles claim | `roles` (app roles) | `role` (issuance rules) | `roles` (needs a mapper) |
| Groups claim | `groups` | `group` (issuance rules) | `groups` (needs a mapper) |
| Userinfo endpoint | not called | not called | called |
| Extra scope | | `allatclaims` | |

Step-by-step setup (Keycloak for development and production, Entra ID with the Azure CLI in bash and PowerShell, ADFS with PowerShell) is in the [full OIDC guide](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/docs/work/oidc-authentication.md) in the repository. Status of those guides, as written there: **Keycloak is tested; the Entra ID and ADFS guides are not tested yet.**

## Under an ingress path

If the dashboard is served under a path, the backend must know it, or the redirect addresses point outside the dashboard. Use one of:

- the ingress sends `X-Forwarded-Prefix` (NGINX: `nginx.ingress.kubernetes.io/x-forwarded-prefix: /my-path`);
- or `publicBaseUrl` carries the path: `https://my-host/my-path` (it wins over the header).

Register `https://my-host/my-path/signin-oidc` and `.../signout-callback-oidc` at the provider.

## Sessions

- Sessions live **in memory**. The cookie carries only a random key; logging out deletes the session, so a copied cookie is dead afterwards.
- **Idle timeout** is sliding; **absolute timeout** counts from sign-in and activity does not extend it. The idle deadline is renewed only after half of it has passed, so an idle session ends between half and all of `idleTimeoutMinutes` after the last activity.
- A **restart (new pod) drops every session**. Users are challenged again, and while the provider's own session is alive they come back without typing anything.
- Only the id token is kept (for the provider's logout). A user disabled at the provider keeps access until a timeout.
- The cookie encryption keys live in an `emptyDir` (`/data-protection-keys`), so a new pod has new keys.
- More than one replica is not supported (it would need a shared key ring and session store).

## Using it

- Sign-in happens on its own on the first visit and whenever the session ended.
- **Sign out**: the user button in the toolbar, then log out. It ends the session, signs out at the provider (if it offers an end-session endpoint) and returns to the dashboard.
- The user button (shown only with authentication on) displays your name and roles. `GET /api/auth/me` returns the same.
- **Audit**: log lines `Audit: signed in`, `Audit: signed out` and `Audit: session expired (idle|absolute timeout)`, with the user. Request log lines carry an `AuthenticatedUser` property.
- A failed sign-in (cancelled, provider error, an old tab) ends on a plain "Sign-in failed" page; the reason is in the dashboard's log.

## Security notes

These protections apply **with authentication on or off**:

- **CORS**: no cross-origin calls unless listed in `cors.allowedOrigins`.
- **Same-origin check**: `POST`, `PUT`, `PATCH`, `DELETE` and WebSocket upgrades from another origin get a `403`.
- **Security headers** on every response: `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Content-Security-Policy: frame-ancestors 'none'`, `Referrer-Policy: no-referrer`.
- **Cookies**: `HttpOnly`, `SameSite=Lax`, and `Secure` with the `__Host-` prefix in production.

> **Set `forwardedHeaders.knownNetworks`.** With both lists empty, anyone who reaches the pod directly can fake the client IP, which ends up in the audit logs.

## Limits

- Authentication only; no roles are enforced.
- One provider at a time.
- Single instance.
- A user removed at the provider keeps access until the idle or absolute timeout.
- A link opened in a new tab can show a bare `401` if the session expired exactly then; it works after the next sign-in.

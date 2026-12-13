# Authentication

> **TL;DR** The dashboard can require a sign-in with an OpenID Connect identity provider (Entra ID, ADFS, Keycloak or any standard OIDC provider). The whole sign-in happens in the **backend**; the browser holds only an encrypted cookie, never a token. It is **off by default** (everything is anonymous). It is **authentication only**: once signed in, a user sees and can do everything; roles are shown but not checked. It needs HTTPS in front, a client registered at the provider, and **one replica**. How it works inside is in [OIDC and Sessions](OIDC-and-Sessions).

## What it does, and what it does not

| It does | It does not |
|---|---|
| Requires a signed-in user for every page and API call | Check roles or groups: there is no authorization yet |
| Ends sessions on an idle or absolute timeout, and on log out | Support more than one identity provider at a time |
| Logs who signed in and out (audit lines) | Keep an access or refresh token: the dashboard calls no other API |
| Shows your name and roles in the user menu | Notice a user disabled at the provider until the session times out |

Not behind the sign-in: `/healthz/live` and `/healthz/ready` (the probes), `/metrics`, and the JS/CSS bundles (they hold no data). An unauthenticated call to `/api/*` gets a `401`, not a redirect.

> **Fails closed.** Enabled but misconfigured (no authority, client id or secret, an unknown preset, bad timeouts or `publicBaseUrl`) stops the dashboard at startup, with the reasons listed together. It never falls back to running without authentication. The Helm chart also refuses to install without an authority, a client id and a client secret (`clientSecret` or `existingSecret`).

## What you need

- **HTTPS in front.** The dashboard speaks plain HTTP behind an ingress that terminates TLS. In production its cookies are `Secure` with the `__Host-` prefix, so the browser must reach the ingress over HTTPS.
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
| `authentication.enabled` | Turns authentication on (default `false`) |
| `oidc.preset` | `Generic`, `Entra`, `Adfs` or `Keycloak`: the defaults of the claim settings |
| `oidc.authority` | **Required.** The issuer, for example `https://login.microsoftonline.com/<tenant>/v2.0` |
| `oidc.clientId` | **Required** |
| `oidc.clientSecret` | Stored in the chart's secret; ignored when `existingSecret` is set. Prefer `existingSecret`, so the secret is not in your values file |
| `oidc.existingSecret`, `existingSecretKey` | An existing secret with the client secret (default key `client-secret`) |
| `oidc.scopes` | Space-separated (default `openid profile email`) |
| `oidc.nameClaimType`, `roleClaimType`, `groupsClaimType` | Empty: from the preset |
| `oidc.getClaimsFromUserInfoEndpoint` | `""`, `"true"` or `"false"`; empty: from the preset |
| `oidc.requireHttpsMetadata` | The discovery document must be HTTPS (default `true`) |
| `session.idleTimeoutMinutes` | Sliding timeout (default 60) |
| `session.absoluteTimeoutHours` | Timeout from sign-in (default 12); the idle timeout must not be longer |
| `publicBaseUrl` | The public address, with a path if there is one. Recommended with authentication |
| `forwardedHeaders.knownNetworks`, `knownProxies` | Who may set the `X-Forwarded-*` headers (the ingress controller). **Set one of them** (below) |
| `cors.allowedOrigins` | Origins allowed to call the API from another origin (comma delimited). Empty: same origin only |

## Providers

The flow is identical; only the claims differ, and the **preset** fills their defaults. Anything can still be overridden with the `*ClaimType` values.

| | Generic | Entra ID | ADFS | Keycloak |
|---|---|---|---|---|
| Authority | the issuer | `https://login.microsoftonline.com/<tenant>/v2.0` | `https://<adfs>/adfs` | `https://<keycloak>/realms/<realm>` |
| Name claim | `preferred_username` | `preferred_username` | `upn` | `preferred_username` |
| Roles claim | `roles` | `roles` (app roles) | `role` (issuance rules) | `roles` (needs a mapper) |
| Groups claim | `groups` | `groups` | `group` (issuance rules) | `groups` (needs a mapper) |
| Userinfo endpoint | called | not called | not called | called |
| Extra scope | | | `allatclaims` | |

Roles and groups only matter for what the user menu shows today, but the claims are read already, so the day authorization arrives the setup will not change.

> **What was tested.** **Entra ID, in production** (HTTPS behind an ingress, the form-post callback, the `__Host-` cookies): this is the verified path. **Keycloak** was tested in development mode (plain HTTP). **ADFS** was **not** tested; its setup guide is written from the documentation, and the `allatclaims` scope in particular is still to verify. (The step-by-step setup guides in the repository carry their own status lines, which may be older than this one.)

Step-by-step setup for each provider (Keycloak for development and production, Entra ID with the Azure CLI in bash and PowerShell, ADFS with PowerShell) is planned for [Recipes](Recipes).

## Under an ingress path

If the dashboard is served under a path, the backend must know it, or the redirect addresses point outside the dashboard. Use one of:

- the ingress sends `X-Forwarded-Prefix` (NGINX: `nginx.ingress.kubernetes.io/x-forwarded-prefix: /my-path`);
- or `publicBaseUrl` carries the path: `https://my-host/my-path` (it wins over the header).

Register `https://my-host/my-path/signin-oidc` and `.../signout-callback-oidc` at the provider.

## Using it

- Sign-in happens on its own on the first visit, and whenever the session ended. The page you were on is restored.
- The **user menu** (the person icon in the toolbar, shown only with authentication on) shows your display name, a badge with the sign-in name, your roles, and **Log out**. Log out ends the session, signs out at the provider (if it offers an end-session endpoint) and returns to the dashboard. `GET /api/auth/me` returns the same data.
- **Sessions.** The idle timeout is sliding; the absolute timeout counts from sign-in and activity does not extend it. A **restart drops every session**: users are sent to sign in again, and while the provider's own session is alive they come back without typing anything.
- **Audit.** The log has `Audit: signed in`, `Audit: signed out` and `Audit: session expired (idle|absolute timeout)` lines, with the user. Request log lines carry an `AuthenticatedUser` property.

## Security that is on with or without authentication

- **CORS:** no cross-origin calls unless listed in `cors.allowedOrigins`.
- **Same-origin check:** `POST`, `PUT`, `PATCH`, `DELETE` and WebSocket upgrades from another origin get a `403`.
- **Security headers** on every response: `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Content-Security-Policy: frame-ancestors 'none'`, `Referrer-Policy: no-referrer`.
- **Cookies:** `HttpOnly`, `SameSite=Lax`, and `Secure` with the `__Host-` prefix in production.

> **Set `forwardedHeaders.knownNetworks` (or `knownProxies`).** With both empty, anyone who reaches the pod directly can fake the client IP, which ends up in the audit logs.

## When something is off

| Symptom | Likely cause |
|---|---|
| The dashboard does not start after enabling | The log lists what is misconfigured (authority, client id, secret, timeouts, `publicBaseUrl`) |
| "Sign-in failed" page | The user cancelled, a stale tab, or a provider error. The reason is in the dashboard's log, never on the page |
| The provider says the redirect URI is invalid | The registered URIs differ from `<public base url>/signin-oidc`; check `publicBaseUrl`, the forwarded headers and the path |
| A loop back to the provider | A cookie that is not kept (HTTP instead of HTTPS in front, a `__Host-` cookie refused). The page stops redirecting after one try in 30 seconds and shows "Signing in again did not work. Reload the page, or contact your administrator." |
| Signed in, but no name or roles | The claims differ from the preset: check `nameClaimType`, `roleClaimType` and, for Keycloak, the role and group mappers |
| Everybody is signed out | A restart or a new pod: the sessions and the cookie keys are per pod |
| A link opened in a new tab shows a bare 401 | The session expired exactly then; it works after the next sign-in |

## Limits

- Authentication only; no roles are enforced.
- One provider at a time.
- A single instance: more than one replica is not supported.
- A user removed at the provider keeps access until the idle or absolute timeout.

## See also

- [OIDC and Sessions](OIDC-and-Sessions): the flow, the cookies, the session store, the checks at the edge.
- [Security Model](Security-Model).
- [Installation](Installation): the ingress and the Helm chart.
- [Troubleshooting](Troubleshooting).

*Read in the 2.0 code: the validation and its messages, the presets and their defaults, the cookie and OIDC settings, the session rules, the callback and logout endpoints, the user menu, the sign-in loop guard, and the chart values. The security headers (also read in the code). Entra in production and Keycloak in development are tested by the maintainer, not by me for this page; I ran no sign-in.*

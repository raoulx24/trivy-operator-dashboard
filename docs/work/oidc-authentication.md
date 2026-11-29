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
> With `Authentication:Enabled` = false (the default), everything is anonymous, as before. Enabled but misconfigured (no authority, client id or secret, unknown preset, bad timeouts or `PublicBaseUrl`) stops the dashboard at startup; it never falls back to running unauthenticated. The Helm chart refuses to install without an authority, a client id or a client secret (`clientSecret` or `existingSecret`); the other checks happen at startup.

### Sessions

- Kept **in memory** (the dashboard is single instance). The cookie carries only a random session key; logout deletes the session, so a copied cookie is dead afterwards.
- **Idle timeout** (sliding, renewed by activity) and **absolute timeout** (from sign-in, activity does not extend it). The idle deadline is renewed only once more than half of it has passed (the ASP.NET cookie behaviour), so an idle session ends between half and all of `IdleTimeoutMinutes` after the last activity.
- A restart (new pod) drops all sessions: the next call is challenged again, and while the provider's own session is alive, the user comes back without typing anything (the page goes through the sign-in once).
- The SignalR connections close when the session expires and reconnect with the renewed cookie. SignalR only knows the expiry at connect time, so an active user's connection also blips once at the original idle deadline. The expiry it knows is the session's real deadline (the earlier of the idle and the absolute one), so a live connection also closes at the absolute timeout.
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
| `Cors:AllowedOrigins` | `CORS__ALLOWEDORIGINS` | empty | origins allowed to call the API from another origin, comma delimited. Empty: none, in every environment (the UI is same-origin; in dev through the `ng serve` proxy) |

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

The redirect URIs to register are always `<public base url>/signin-oidc` and `<public base url>/signout-callback-oidc`; for local development, `http://localhost:4200/signin-oidc` and `http://localhost:4200/signout-callback-oidc` (see [Local development](#local-development)).

## Under an ingress path

When the dashboard is served under a path (`https://my-host/my-path/`, the ingress strips the path, see [tips and tricks](../tips-and-tricks.md#using-path-in-ingress)), the backend must know the path, or the redirect URIs and the return URLs point outside the dashboard. Either:

- the ingress sends `X-Forwarded-Prefix`; for NGINX: `nginx.ingress.kubernetes.io/x-forwarded-prefix: /my-path`
- or `PublicBaseUrl` carries the path: `https://my-host/my-path` (it wins over the header)

The redirect URIs to register are then `https://my-host/my-path/signin-oidc` and `.../signout-callback-oidc`.

## Setup guides

The guides use the role `dashboard-viewer` as the example; the dashboard does not check role names yet (authentication only), it only shows them in "who am I".

### Keycloak: local development

Tested. A throwaway Keycloak in dev mode (plain HTTP, built-in H2 database), e.g. on a local VM.

**1. Run Keycloak**, with its data on the host (it runs as UID 1000):

```bash
sudo mkdir -p /opt/keycloak/data
sudo chown -R 1000:1000 /opt/keycloak/data

docker run -d --name keycloak -p 8080:8080 \
  -v /opt/keycloak/data:/opt/keycloak/data \
  -e KC_BOOTSTRAP_ADMIN_USERNAME=admin -e KC_BOOTSTRAP_ADMIN_PASSWORD=admin \
  quay.io/keycloak/keycloak:26.4.0 start-dev
```

The bootstrap admin is created only on the first start, against an empty database. Admin console: `http://<keycloak-host>:8080`.

**2. Configure it** (admin console):

1. **Realm**: realm dropdown > **Create realm** > `trivy`.
2. **Client**: **Clients > Create client**
   - OpenID Connect, Client ID `trivy-dashboard`
   - **Client authentication: On**, **Standard flow: On**, Direct access grants: Off
   - Root URL `http://localhost:4200`
   - Valid redirect URIs `http://localhost:4200/signin-oidc`
   - Valid post logout redirect URIs `http://localhost:4200/signout-callback-oidc`
3. **Secret**: the client's **Credentials** tab > Client secret.
4. **Role**: **Realm roles > Create role** > `dashboard-viewer` (a **realm** role, not a role under the client).
5. **Mappers**: **Clients > trivy-dashboard > Client scopes > trivy-dashboard-dedicated > Add mapper > By configuration**:
   - **User Realm Role**: name `roles`, Token Claim Name `roles`, **Multivalued On**, **Add to ID token On**
   - optional **Group Membership**: name `groups`, Token Claim Name `groups`, Full group path Off, **Add to ID token On**
6. **User**: **Users > Add user** (username, email, first/last name, Email verified On) > **Credentials**: set a password, Temporary Off > **Role mapping > Assign role > Realm roles** > `dashboard-viewer`.

> **Note: realm roles in the claim**  
> The User Realm Role mapper also adds Keycloak's default roles (`default-roles-trivy`, `offline_access`, `uma_authorization`) next to `dashboard-viewer`. A **client** role needs the **User Client Role** mapper instead (Client ID `trivy-dashboard`); it does not show under "Realm roles" when assigning.

**3. Dashboard**: `appsettings.Development.json` (git ignored):

```json
{
  "Authentication": {
    "Enabled": true,
    "Oidc": {
      "Preset": "Keycloak",
      "Authority": "http://<keycloak-host>:8080/realms/trivy",
      "ClientId": "trivy-dashboard",
      "ClientSecret": "<the client secret>",
      "RequireHttpsMetadata": false
    },
    "Session": {
      "IdleTimeoutMinutes": 2
    }
  }
}
```

- `RequireHttpsMetadata: false` because dev Keycloak is plain HTTP; `IdleTimeoutMinutes: 2` only to see an expiry quickly.
- Use the same Keycloak address in the browser and in `Authority` (the issuer is derived from the host name Keycloak is called with). The redirect URIs stay `localhost:4200`: the redirects happen in the browser, Keycloak never calls the dashboard.
- Keycloak's realm default "Require SSL: external requests" allows plain HTTP from private addresses (192.168.x, 10.x, 172.16-31.x); from anything else, set **Realm settings > General > Require SSL** to none (dev only).

### Keycloak: production (HTTPS)

Keycloak itself runs in production mode with TLS (its own docs cover that). What matters for the dashboard:

- **Keycloak behind an ingress** that terminates TLS: its issuer must be the public https address, e.g. with `KC_HOSTNAME=https://keycloak.example.com`, `KC_PROXY_HEADERS=xforwarded` and `KC_HTTP_ENABLED=true`. Check `https://keycloak.example.com/realms/<realm>/.well-known/openid-configuration`: `issuer` must start with `https://`.
- **Client**: as in local development, with the production redirect URIs: Root URL `https://trivy.example.com`, Valid redirect URIs `https://trivy.example.com/signin-oidc`, Valid post logout redirect URIs `https://trivy.example.com/signout-callback-oidc`. Same role and mappers.
- **Realm**: keep "Require SSL" at its default (or all requests).

```bash
kubectl -n trivy-operator-dashboard create secret generic trivy-dashboard-oidc \
  --from-literal=client-secret='<the client secret>'
```

```yaml
publicBaseUrl: "https://trivy.example.com"

forwardedHeaders:
  knownNetworks: "10.244.0.0/16"            # the ingress controller pods

authentication:
  enabled: true
  oidc:
    preset: Keycloak
    authority: "https://keycloak.example.com/realms/<realm>"
    clientId: "trivy-dashboard"
    existingSecret: "trivy-dashboard-oidc"
    existingSecretKey: "client-secret"
```

`requireHttpsMetadata` stays `true` (the default). `authentication.oidc.clientSecret` also works (the chart stores it in its own secret), but then the secret is in your values file.

### Entra ID (Azure CLI)

Not tested yet. Run with `az login` done by someone allowed to create app registrations and assign app roles. Replace the URLs and the group. Two versions of the same steps: bash, and PowerShell.

**Bash:**

```bash
PUBLIC_BASE_URL="https://trivy.example.com"
TENANT_ID=$(az account show --query tenantId -o tsv)

# 1. the app registration (web platform, redirect URIs; add the localhost:4200 ones for dev if needed)
APP_ID=$(az ad app create \
  --display-name "Trivy Operator Dashboard" \
  --sign-in-audience AzureADMyOrg \
  --web-redirect-uris "$PUBLIC_BASE_URL/signin-oidc" "$PUBLIC_BASE_URL/signout-callback-oidc" \
  --query appId -o tsv)

# 2. the app role (value = what ends up in the roles claim)
ROLE_ID=$(uuidgen)
cat > app-roles.json <<EOF
[
  {
    "allowedMemberTypes": ["User"],
    "description": "View the Trivy Operator Dashboard",
    "displayName": "Dashboard Viewer",
    "id": "$ROLE_ID",
    "isEnabled": true,
    "value": "dashboard-viewer"
  }
]
EOF
az ad app update --id "$APP_ID" --app-roles @app-roles.json

# 3. the enterprise application (service principal), with "Assignment required" on
SP_ID=$(az ad sp create --id "$APP_ID" --query id -o tsv)
az ad sp update --id "$SP_ID" --set appRoleAssignmentRequired=true

# 4. a client secret (shown once; --append keeps existing secrets)
CLIENT_SECRET=$(az ad app credential reset --id "$APP_ID" --append \
  --display-name "trivy-dashboard" --years 1 --query password -o tsv)

# 5. assign a group to the role (direct members only; needs Entra ID P1/P2)
GROUP_ID=$(az ad group show --group "Trivy Dashboard Viewers" --query id -o tsv)
az rest --method POST \
  --uri "https://graph.microsoft.com/v1.0/groups/$GROUP_ID/appRoleAssignments" \
  --headers "Content-Type=application/json" \
  --body "{\"principalId\":\"$GROUP_ID\",\"resourceId\":\"$SP_ID\",\"appRoleId\":\"$ROLE_ID\"}"

echo "authority: https://login.microsoftonline.com/$TENANT_ID/v2.0"
echo "clientId:  $APP_ID"
```

**PowerShell** (Windows PowerShell 5.1 and PowerShell 7):

```powershell
$ErrorActionPreference = 'Stop'

$publicBaseUrl = 'https://trivy.example.com'
$groupName     = 'Trivy Dashboard Viewers'

# az is a native command: a failure does not throw, so check its exit code after every call
function Assert-AzSucceeded([string] $step) {
  if ($LASTEXITCODE -ne 0) { throw "az failed at: $step" }
}

# JSON goes to az through files (@file), never as a quoted argument: Windows PowerShell 5.1 (and PowerShell
# before 7.3) strip the inner double quotes when passing arguments to native commands. Written as UTF-8 without
# BOM, which 5.1's Out-File / Set-Content do not do
function Write-JsonFile([string] $name, $value) {
  $path = Join-Path ([System.IO.Path]::GetTempPath()) $name
  [System.IO.File]::WriteAllText($path, (ConvertTo-Json -InputObject $value -Depth 5))
  return $path
}

$tenantId = az account show --query tenantId -o tsv
Assert-AzSucceeded 'account show'

# 1. the app registration (web platform, redirect URIs; add the localhost:4200 ones for dev if needed)
$appId = az ad app create `
  --display-name 'Trivy Operator Dashboard' `
  --sign-in-audience AzureADMyOrg `
  --web-redirect-uris "$publicBaseUrl/signin-oidc" "$publicBaseUrl/signout-callback-oidc" `
  --query appId -o tsv
Assert-AzSucceeded 'app create'

# 2. the app role (value = what ends up in the roles claim); -InputObject keeps the one-element array an array
$roleId = [guid]::NewGuid().ToString()
$appRolesFile = Write-JsonFile 'app-roles.json' @(
  [ordered]@{
    allowedMemberTypes = @('User')
    description        = 'View the Trivy Operator Dashboard'
    displayName        = 'Dashboard Viewer'
    id                 = $roleId
    isEnabled          = $true
    value              = 'dashboard-viewer'
  }
)
az ad app update --id $appId --app-roles "@$appRolesFile"
Assert-AzSucceeded 'app update (app roles)'

# 3. the enterprise application (service principal), with "Assignment required" on
$spId = az ad sp create --id $appId --query id -o tsv
Assert-AzSucceeded 'sp create'
az ad sp update --id $spId --set appRoleAssignmentRequired=true
Assert-AzSucceeded 'sp update'

# 4. a client secret (shown once; --append keeps existing secrets)
$clientSecret = az ad app credential reset --id $appId --append `
  --display-name 'trivy-dashboard' --years 1 --query password -o tsv
Assert-AzSucceeded 'credential reset'

# 5. assign a group to the role (direct members only; needs Entra ID P1/P2)
$groupId = az ad group show --group $groupName --query id -o tsv
Assert-AzSucceeded 'group show'
$assignmentFile = Write-JsonFile 'app-role-assignment.json' ([ordered]@{
  principalId = $groupId
  resourceId  = $spId
  appRoleId   = $roleId
})
az rest --method POST `
  --uri "https://graph.microsoft.com/v1.0/groups/$groupId/appRoleAssignments" `
  --headers 'Content-Type=application/json' `
  --body "@$assignmentFile"
Assert-AzSucceeded 'app role assignment'

Remove-Item $appRolesFile, $assignmentFile

"authority: https://login.microsoftonline.com/$tenantId/v2.0"
"clientId:  $appId"
```

- A user instead of a group: the same `az rest` call on `https://graph.microsoft.com/v1.0/users/<user object id>/appRoleAssignments`, with `principalId` = the user's object id.
- Leave the groups claim off (the default: no `groupMembershipClaims`): the id token then carries only `roles`.
- The secret expires (here after a year): an expired secret means nobody can sign in. Put a reminder somewhere.
- The PowerShell version also runs on Linux/macOS with PowerShell 7 (`pwsh`).

The secret is in `$CLIENT_SECRET` (bash) / `$clientSecret` (PowerShell); create the Kubernetes secret from the same session:

```bash
kubectl -n trivy-operator-dashboard create secret generic trivy-dashboard-oidc \
  --from-literal=client-secret="$CLIENT_SECRET"
```

```powershell
kubectl -n trivy-operator-dashboard create secret generic trivy-dashboard-oidc `
  --from-literal=client-secret=$clientSecret
```

```yaml
publicBaseUrl: "https://trivy.example.com"

forwardedHeaders:
  knownNetworks: "10.244.0.0/16"            # the ingress controller pods

authentication:
  enabled: true
  oidc:
    preset: Entra
    authority: "https://login.microsoftonline.com/<tenant-id>/v2.0"
    clientId: "<app id>"
    existingSecret: "trivy-dashboard-oidc"
    existingSecretKey: "client-secret"
```

For local development, add `http://localhost:4200/signin-oidc` and `http://localhost:4200/signout-callback-oidc` to `--web-redirect-uris` (or a separate dev app registration), and use the same values in `appsettings.Development.json` (`"Preset": "Entra"`, the authority, the app id, the secret).

> **Note: groups and nesting**  
> Assigning a group to an app role covers its **direct members only**: members of nested groups do not get the role. Group assignment needs Entra ID P1/P2 (the free tier assigns users only). Role changes apply at the next sign-in.

### ADFS (PowerShell)

> **Not tested** - written from the ADFS documentation, without an ADFS at hand. Check it at the first ADFS test, especially the `allatclaims` behaviour (the claims of the issuance rules in the id token).

ADFS 2016 or later, PowerShell as an ADFS administrator on the ADFS server. The server application (the dashboard) and the web API share the same identifier (the client id): with `allatclaims`, ADFS then puts the web API's issuance rule claims into the id token, with no `resource` parameter needed.

```powershell
$publicBaseUrl = "https://trivy.example.com"
$groupName     = "Trivy Operator Dashboard"
$clientId      = [guid]::NewGuid().ToString()

# 1. the application group
New-AdfsApplicationGroup -Name $groupName

# 2. the server application (confidential client); the generated secret is shown once
Add-AdfsServerApplication -Name "$groupName - server" -ApplicationGroupIdentifier $groupName `
  -Identifier $clientId `
  -RedirectUri "$publicBaseUrl/signin-oidc", "$publicBaseUrl/signout-callback-oidc" `
  -GenerateClientSecret

# 3. the issuance transform rules: upn, and the role from an AD group (its SID)
$groupSid = (Get-ADGroup "Trivy Dashboard Viewers").SID.Value
$rules = @"
@RuleName = "upn"
c:[Type == "http://schemas.microsoft.com/ws/2008/06/identity/claims/windowsaccountname", Issuer == "AD AUTHORITY"]
 => issue(store = "Active Directory", types = ("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/upn"), query = ";userPrincipalName;{0}", param = c.Value);

@RuleName = "dashboard-viewer role"
c:[Type == "http://schemas.microsoft.com/ws/2008/06/identity/claims/groupsid", Value == "$groupSid", Issuer == "AD AUTHORITY"]
 => issue(Type = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role", Value = "dashboard-viewer");
"@

# 4. the web API, same identifier as the client
Add-AdfsWebApiApplication -Name "$groupName - web api" -ApplicationGroupIdentifier $groupName `
  -Identifier $clientId `
  -AccessControlPolicyName "Permit everyone" `
  -IssuanceTransformRules $rules

# 5. the scopes the dashboard asks for
Grant-AdfsApplicationPermission -ClientRoleIdentifier $clientId -ServerRoleIdentifier $clientId `
  -ScopeNames openid, profile, email, allatclaims

"authority: https://<adfs host>/adfs"
"clientId:  $clientId"
```

- `Get-ADGroup` needs the ActiveDirectory module; or take the group's SID from AD Users and Computers.
- In the JWT, ADFS shortens the claim types: `upn`, `role` (and `group`), which is what the `Adfs` preset reads. A user in several role groups gets one `role` claim per rule that matches.
- `"Permit everyone"`: everybody who can sign in at ADFS gets in (with no role when not in the group). To limit the sign-in to the group, use an access control policy that permits only that group.

```yaml
publicBaseUrl: "https://trivy.example.com"

forwardedHeaders:
  knownNetworks: "10.244.0.0/16"            # the ingress controller pods

authentication:
  enabled: true
  oidc:
    preset: Adfs                            # also asks for the allatclaims scope
    authority: "https://adfs.example.com/adfs"
    clientId: "<client id>"
    existingSecret: "trivy-dashboard-oidc"
    existingSecretKey: "client-secret"
```

### Local development

- Put the `Authentication` section in `appsettings.Development.json` (git ignored), with the dev client of your provider (see the Keycloak guide above for a full example).
- Run the frontend with `npm start` (`ng serve`) and open `http://localhost:4200`: the dev proxy (`proxy.conf.js`) forwards `/api`, `/auth`, the OIDC callbacks, swagger and the hubs to the backend (`http://localhost:5032`), so everything is same-origin, as in production.
- Register `http://localhost:4200/signin-oidc` and `http://localhost:4200/signout-callback-oidc` at the provider.
- Out of production, the cookies are not `Secure` and the provider answers with `response_mode=query`, so plain HTTP works.

## Using it

- **Sign-in** happens by itself on the first visit, and again whenever the session ended.
- **Sign-out**: the user button in the toolbar > log out (or open `<public base url>/auth/logout`). It ends the session, then signs out at the provider (when it offers an end-session endpoint) and comes back to the dashboard, which starts a new sign-in. Without an end-session endpoint the provider's session stays alive, so that new sign-in goes through without typing anything.
- **Who am I**: `GET /api/auth/me` returns `{ isAuthenticationEnabled, isAuthenticated, name, roles }` (no sign-in needed to call it). The user button in the toolbar shows the name and roles; it is there only with authentication on.
- **Audit**: `Audit: signed in`, `Audit: signed out` and `Audit: session expired (idle|absolute timeout)` log lines, with the user (name claim, and `oid` for Entra or `sub`). Every log line written during a request, and the request line itself, carry an `AuthenticatedUser` property.
- A sign-in that fails at the provider (cancelled, provider error, an old tab) ends on a plain "Sign-in failed" page; the reason is in the dashboard's log.
- If signing in again does not help (every call still 401, e.g. a misconfiguration), the page stops after one attempt and shows an error instead of looping.

## Security notes

These come with the feature and apply **with authentication on or off**: the state-changing endpoints (scans, rebuilds, watcher recreate, ...) must not be callable, and the API not readable, from another site a user happens to open.

- **CORS**: no cross-origin calls (unless `Cors:AllowedOrigins`), in production and in dev.
- **Same-origin check**: POST/PUT/PATCH/DELETE and WebSocket upgrades from another origin get a 403. Calls without browser headers (curl, scripts) pass; with authentication on they need the session cookie anyway. The one exception is the POST to `/signin-oidc` (exact path, POST only, authentication on): in production the provider posts the authorization code back from its own site (`form_post`, so the code stays out of the ingress logs). That endpoint is protected by the OIDC handler itself (state, the encrypted correlation cookie, the nonce and PKCE).
- **Security headers** on every response: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` + `Content-Security-Policy: frame-ancestors 'none'`, `Referrer-Policy: no-referrer`.
- **Cookies**: `HttpOnly`, `SameSite=Lax`, `Secure` with the `__Host-` prefix in production. The authorization code comes back as a form post in production, so it stays out of the ingress access logs.

## Limits

- **Authentication only**: every signed-in user sees and can do everything. `ICurrentUser` (id, name, roles, groups) is in place for the authorization to come.
- **One provider** at a time; no provider picker.
- **Single instance**: sessions and keys are per pod; a restart signs everybody out (usually silently through the provider's session).
- **Revocation**: a user disabled or removed at the provider keeps access until the idle or absolute timeout.
- **New tabs**: a link opened in a new tab (some exports, the history pages) shows a bare 401 if the session expired exactly then; it works again after the next sign-in.
- **Expiry audit lines can come late**: when the user comes back after the deadline, the line is written at that request. When nobody comes back, the session is cleaned up lazily and the line comes with that (at most about a minute after the next activity on the session store, i.e. any signed-in request).
- `requestedBy` (scan on demand) is still empty.
- Considered and set aside:
  - OpenIddict instead of the ASP.NET Core OIDC handler: the dashboard is only a client, with one provider and no downstream API calls; its extras would only add a dependency.
  - Keys from a secret: the key ring is a set of XML files the app rotates, not one key; it would have to be created and rotated by hand.
  - Redis/Valkey for sessions and keys: not needed with a single instance.
- Later: `private_key_jwt` (certificate instead of client secret), a full Content Security Policy, back-channel logout.

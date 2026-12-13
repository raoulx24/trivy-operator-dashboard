# Recipes

> **TL;DR** Worked, copy-and-adapt examples for the things the other pages only describe: **signing in** with Keycloak, Entra ID or ADFS, **serving under a path** behind NGINX, and the **Scan On Demand** pod templates (OpenShift, service mesh, dedicated nodes) with a **disconnected** init container. Each recipe says what was tested. Replace the host names, tenant, group and registry with yours.

| I want to... | Recipe |
|---|---|
| Sign in with Keycloak | [Keycloak](#keycloak-local-development) (dev, then production) |
| Sign in with Entra ID | [Entra ID](#entra-id-azure-cli) |
| Sign in with ADFS | [ADFS](#adfs-powershell) |
| Serve the dashboard under `/my-path` | [Under an ingress path](#serving-under-an-ingress-path) |
| Make scan pods fit OpenShift, a mesh, or dedicated nodes | [Scan pod templates](#openshift-restricted-scc) (OpenShift, mesh, nodes, mounting) |
| Scan in a network with no internet | [A mirrored init container](#a-mirrored-init-container-for-scan-on-demand) |
| Get an alert on new CVEs | [History](History#alerting-on-new-cves) |
| Scan an image without the feature | [Scan On Demand](Scan-On-Demand#without-the-feature-scan-with-a-deployment) |

## Sign-in recipes

The guides use the role `dashboard-viewer` as the example; the dashboard does not check role names yet (authentication only), it only shows them in the user menu. What the settings mean, and how the sign-in works, is in [Authentication](Authentication) and [OIDC and Sessions](OIDC-and-Sessions). Register **`<public base url>/signin-oidc`** and **`<public base url>/signout-callback-oidc`** at the provider.

### Keycloak: local development

**Tested** (development mode). A throwaway Keycloak in dev mode (plain HTTP, built-in H2 database), e.g. on a local VM.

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

**3. Dashboard**: for a **local run** of the backend, `appsettings.Development.json` (git ignored); in a cluster use the Helm values of the next recipe:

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

**Entra sign-in is tested in production** by the maintainer. The Azure CLI scripts below are from the maintainer's notes, which still mark them as not tested, and I have not run them either: read them before you run them. Run with `az login` done by someone allowed to create app registrations and assign app roles. Replace the URLs and the group. Two versions of the same steps: bash, and PowerShell. The role name is only shown in the user menu: the dashboard does not check it ([Authentication](Authentication#what-it-does-and-what-it-does-not)).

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

> **Not tested.** Written from the ADFS documentation, without an ADFS at hand. Check it at the first ADFS test, especially the `allatclaims` behaviour (the claims of the issuance rules in the id token).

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


## Serving under an ingress path

The dashboard works under a path such as `https://my-host/my-path/`, but **the ingress must rewrite the URL** (strip the path before the request reaches the dashboard). How differs per controller; this is **NGINX**:

```yaml
apiVersion: networking.k8s.io/v1
kind: Ingress
metadata:
  annotations:
    nginx.ingress.kubernetes.io/rewrite-target: /$2
    nginx.ingress.kubernetes.io/use-regex: "true"
spec:
  ingressClassName: nginx
  rules:
  - host: my-host
    http:
      paths:
      - backend:
          service:
            name: trivy-operator-dashboard
            port:
              number: 8900
        path: /my-path(/|$)(.*)
        pathType: ImplementationSpecific
```

The three things that matter: the two annotations, a regex path like `/my-path(/|$)(.*)`, and `pathType: ImplementationSpecific` so the regex is read as a regex. Then open it **with the trailing slash**: `https://my-host/my-path/`. Traefik, HAProxy, Istio and others can do the same with their own syntax.

**With sign-in on**, the backend builds the redirect and return URLs itself, so it must know the path. Use one of:

- the ingress sends `X-Forwarded-Prefix`; for NGINX add `nginx.ingress.kubernetes.io/x-forwarded-prefix: /my-path`;
- or set `publicBaseUrl` with the path, e.g. `https://my-host/my-path` (it wins over the header).

Register `https://my-host/my-path/signin-oidc` and `https://my-host/my-path/signout-callback-oidc` at the identity provider. See [Installation](Installation#serving-it-under-a-path).

## Scan On Demand recipes

How the feature works, and the rules the pod template follows, are in [Scan On Demand](Scan-On-Demand#pod-template) and [its internals](Scan-On-Demand-Internals#the-scan-pod). **A template is used as written**: a container with no `securityContext` or `resources` in it gets none, so give every container what your platform needs. The namespace, service account and pull secret are in the [setup](Scan-On-Demand#setup); the chart creates the Role and RoleBinding for the pods when `scanOnDemand.rbac.create` is on.

### OpenShift (restricted SCC)

No user ids: the SCC assigns them.

```yaml
apiVersion: v1
kind: Pod
metadata:
  name: placeholder        # replaced
spec:
  securityContext:
    runAsNonRoot: true
    seccompProfile:
      type: RuntimeDefault
  initContainers:
    - name: placeholder    # name, image and command replaced
      securityContext:
        allowPrivilegeEscalation: false
        capabilities:
          drop: ["ALL"]
      resources:
        requests: { cpu: 1m, memory: 8Mi }
        limits: { cpu: 10m, memory: 16Mi }
  containers:
    - name: placeholder    # name and image replaced
      securityContext:
        allowPrivilegeEscalation: false
        capabilities:
          drop: ["ALL"]
      resources:
        requests: { cpu: 1m, memory: 8Mi }
        limits: { cpu: 10m, memory: 16Mi }
```


### Service mesh, fixed user, dedicated nodes

```yaml
apiVersion: v1
kind: Pod
metadata:
  name: placeholder
  labels:
    team: secops
  annotations:
    sidecar.istio.io/inject: "false"   # no proxy sidecar (it would be scanned too)
spec:
  priorityClassName: low-priority
  nodeSelector:
    workload: tools
  tolerations:
    - key: dedicated
      operator: Equal
      value: tools
      effect: NoSchedule
  securityContext:
    runAsNonRoot: true
    runAsUser: 65535
    runAsGroup: 65535
    seccompProfile:
      type: RuntimeDefault
  initContainers:
    - name: placeholder
      securityContext:
        allowPrivilegeEscalation: false
        readOnlyRootFilesystem: true
        capabilities:
          drop: ["ALL"]
      resources:
        requests: { cpu: 1m, memory: 8Mi }
        limits: { cpu: 10m, memory: 16Mi }
  containers:
    - name: placeholder
      securityContext:
        allowPrivilegeEscalation: false
        readOnlyRootFilesystem: true
        capabilities:
          drop: ["ALL"]
      resources:
        requests: { cpu: 1m, memory: 8Mi }
        limits: { cpu: 10m, memory: 16Mi }
```


### Mounting the template

Keep the template in a ConfigMap:

```sh
kubectl create configmap scan-pod-template -n trivy-operator-dashboard --from-file=scan-pod.yaml
```

Mount it in the dashboard's Deployment and point `PodTemplateFile` at it:

```yaml
spec:
  template:
    spec:
      containers:
        - name: trivy-operator-dashboard
          env:
            - name: SCANONDEMAND__PODTEMPLATEFILE
              value: /config/scan-pod.yaml
          volumeMounts:
            - name: scan-pod-template
              mountPath: /config
              readOnly: true
      volumes:
        - name: scan-pod-template
          configMap:
            name: scan-pod-template
```

> **The chart cannot mount extra volumes** (there is no value for it), so this needs a patched Deployment: a kustomize patch, or a Helm post-renderer. The template is read **once at startup**: restart the dashboard after changing it. An invalid template turns the feature off, with the reason in the log and on the page.

### A mirrored init container for Scan On Demand

In a network with no internet the scan pod's **init container** image must come from your registry. The default is `registry.k8s.io/pause:3.10`; mirror it, or any small image, and set the chart values:

```yaml
scanOnDemand:
  enabled: true
  initContainerImage: "myregistry.local/mirror/pause:3.10"
```

An image **without** a blocking entrypoint (Alpine, for example) needs a command that never ends:

```yaml
scanOnDemand:
  enabled: true
  initContainerImage: "myregistry.local/mirror/alpine:3.22"
  initContainerCommand: ["tail", "-f", "/dev/null"]
```

(The older notes show the same through `SCANONDEMAND__INITCONTAINERIMAGE` in `extraEnvValues`; the chart now has the values.) See also [Air-Gapped Clusters](Air-Gapped-Clusters).

## See also

- [Authentication](Authentication), [OIDC and Sessions](OIDC-and-Sessions)
- [Scan On Demand](Scan-On-Demand), [Scan On Demand Internals](Scan-On-Demand-Internals)
- [Installation](Installation), [Configuration Reference](Configuration-Reference)

*The Keycloak, Entra, ADFS, template and mounting examples are the maintainer's, copied from the project notes with the status lines updated; the ingress example is from the old tips page and was checked against the installation page. Status: Keycloak dev mode and Entra sign-in in production are tested; the Entra CLI scripts, the ADFS guide and the templates were **not run by me**. The chart now has dedicated values for Scan On Demand, so the old "use extraEnvValues" examples were replaced.*

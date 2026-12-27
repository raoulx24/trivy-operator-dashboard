using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Credentials;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Models;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Serializations;
using TrivyOperator.Dashboard.Infrastructure.Shared.Utils;

namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Services;

// the OCI distribution API over HTTPS
// authentication: a request goes out with the cached bearer token (or the credential's registry token) if any; on a
// 401 the WWW-Authenticate challenge is answered once (Bearer: a token from the realm, anonymous or with the
// credential; Basic: the credential) and the request is retried
// failures are returned as results, never thrown (except cancellation), and never logged with credentials or tokens
public sealed class RegistryClient(
    HttpClient httpClient,
    IRegistryCredentialProvider credentials,
    RegistryTokenCache tokens,
    IOptionsMonitor<ImageUpdatesOptions> options,
    ILogger<RegistryClient> logger
) : IRegistryClient
{
    private const string OciIndex = "application/vnd.oci.image.index.v1+json";
    private const string DockerManifestList = "application/vnd.docker.distribution.manifest.list.v2+json";
    private const string OciManifest = "application/vnd.oci.image.manifest.v1+json";
    private const string DockerManifest = "application/vnd.docker.distribution.manifest.v2+json";
    private const string DigestHeader = "Docker-Content-Digest";
    private const string ReferenceTypeAnnotation = "vnd.docker.reference.type";
    private const string AttestationManifest = "attestation-manifest";
    private const string UnknownPlatform = "unknown";
    private const string TokenClientId = "trivy-operator-dashboard";
    private const int TagsPageSize = 1000;

    private static readonly string[] ManifestMediaTypes = [OciIndex, DockerManifestList, OciManifest, DockerManifest,];

    public Task<ManifestHeadResult> HeadManifest(
        RegistryEndpoint endpoint,
        ImageTag tag,
        CancellationToken ctx = default
    )
    {
        string url = ManifestUrl(endpoint, tag.Value);

        return Execute(
            url,
            async timeoutCtx =>
            {
                using HttpResponseMessage response = await Send(
                    endpoint,
                    () => ManifestRequest(HttpMethod.Head, url),
                    timeoutCtx
                );

                if (!response.IsSuccessStatusCode)
                {
                    (RegistryResultStatus status, string message, TimeSpan? retryAfter) = Failure(response, url);
                    return ManifestHeadResult.Failed(status, message, retryAfter);
                }

                string? mediaType = response.Content.Headers.ContentType?.MediaType;

                if (GetDigestHeader(response) is { } digest)
                {
                    return ManifestHeadResult.Ok(digest, mediaType);
                }

                // a registry that does not send the digest on HEAD: the digest is the sha256 of the manifest's bytes
                using HttpResponseMessage getResponse = await Send(
                    endpoint,
                    () => ManifestRequest(HttpMethod.Get, url),
                    timeoutCtx
                );

                if (!getResponse.IsSuccessStatusCode)
                {
                    (RegistryResultStatus status, string message, TimeSpan? retryAfter) = Failure(getResponse, url);
                    return ManifestHeadResult.Failed(status, message, retryAfter);
                }

                if (GetDigestHeader(getResponse) is { } getDigest)
                {
                    return ManifestHeadResult.Ok(getDigest, getResponse.Content.Headers.ContentType?.MediaType);
                }

                byte[] body = await getResponse.Content.ReadAsByteArrayAsync(timeoutCtx);
                Digest computed = new($"sha256:{Convert.ToHexStringLower(SHA256.HashData(body))}");

                return ManifestHeadResult.Ok(computed, getResponse.Content.Headers.ContentType?.MediaType);
            },
            static message => ManifestHeadResult.Failed(RegistryResultStatus.Error, message),
            ctx
        );
    }

    public Task<IndexChildrenResult> GetIndexChildren(
        RegistryEndpoint endpoint,
        Digest index,
        CancellationToken ctx = default
    )
    {
        string url = ManifestUrl(endpoint, index.Value);

        return Execute(
            url,
            async timeoutCtx =>
            {
                using HttpResponseMessage response = await Send(
                    endpoint,
                    () => ManifestRequest(HttpMethod.Get, url),
                    timeoutCtx
                );

                if (!response.IsSuccessStatusCode)
                {
                    (RegistryResultStatus status, string message, TimeSpan? retryAfter) = Failure(response, url);
                    return IndexChildrenResult.Failed(status, message, retryAfter);
                }

                await using Stream content = await response.Content.ReadAsStreamAsync(timeoutCtx);
                ImageIndexResponse? manifest = await JsonSerializer.DeserializeAsync(
                    content,
                    ImageUpdatesJsonContext.Default.ImageIndexResponse,
                    timeoutCtx
                );

                string? mediaType = response.Content.Headers.ContentType?.MediaType ?? manifest?.MediaType;

                // a single-platform manifest has no children
                if (mediaType is not (OciIndex or DockerManifestList) || manifest?.Manifests is null)
                {
                    return IndexChildrenResult.Ok(new HashSet<Digest>());
                }

                HashSet<Digest> children = [];

                foreach (ImageIndexEntry entry in manifest.Manifests)
                {
                    if (IsAttestation(entry) || string.IsNullOrWhiteSpace(entry.Digest))
                    {
                        continue;
                    }

                    children.Add(new Digest(entry.Digest));
                }

                return IndexChildrenResult.Ok(children);
            },
            static message => IndexChildrenResult.Failed(RegistryResultStatus.Error, message),
            ctx
        );
    }

    // the timeout applies to each page (a registry like docker.elastic.co needs seconds per page of 1000 tags)
    public Task<TagListResult> GetTags(RegistryEndpoint endpoint, int maxTags, CancellationToken ctx = default)
    {
        string firstUrl = $"https://{endpoint.ApiHost}/v2/{endpoint.RepositoryPath}/tags/list?n={TagsPageSize}";

        return Execute(
            firstUrl,
            async callCtx =>
            {
                List<string> tags = [];
                string? url = firstUrl;
                bool isNextRefused = false;
                int pages = 0;

                while (url is not null)
                {
                    if (tags.Count >= Math.Max(1, maxTags))
                    {
                        logger.LogDebug("Tag list of {endpoint} truncated after {count} tags", endpoint, tags.Count);
                        return TagListResult.Ok(tags, true, pages);
                    }

                    string pageUrl = url;
                    using CancellationTokenSource pageCts = CreateTimeout(callCtx);

                    try
                    {
                        using HttpResponseMessage response = await Send(
                            endpoint,
                            () => new HttpRequestMessage(HttpMethod.Get, pageUrl),
                            pageCts.Token
                        );

                        if (!response.IsSuccessStatusCode)
                        {
                            (RegistryResultStatus status, string message, TimeSpan? retryAfter) =
                                Failure(response, pageUrl);
                            return TagListResult.Failed(status, message, retryAfter, pages + 1);
                        }

                        await using (Stream content = await response.Content.ReadAsStreamAsync(pageCts.Token))
                        {
                            TagListResponse? page = await JsonSerializer.DeserializeAsync(
                                content,
                                ImageUpdatesJsonContext.Default.TagListResponse,
                                pageCts.Token
                            );

                            if (page?.Tags is not null)
                            {
                                tags.AddRange(page.Tags);
                            }
                        }

                        (url, isNextRefused) = GetNextPageUrl(response, endpoint);
                    }
                    catch (OperationCanceledException) when (!callCtx.IsCancellationRequested)
                    {
                        return TagListResult.Failed(
                            RegistryResultStatus.Error,
                            $"Timeout while calling {pageUrl}",
                            null,
                            pages + 1
                        );
                    }

                    pages++;
                }

                if (isNextRefused)
                {
                    logger.LogDebug("Tag list of {endpoint} not complete, its next page was refused", endpoint);
                }

                return TagListResult.Ok(tags, isNextRefused, pages);
            },
            static message => TagListResult.Failed(RegistryResultStatus.Error, message),
            ctx,
            false
        );
    }

    // the timeout (per call, unless the action applies its own per request) and the exceptions turned into results
    private async Task<TResult> Execute<TResult>(
        string url,
        Func<CancellationToken, Task<TResult>> action,
        Func<string, TResult> error,
        CancellationToken ctx,
        bool timeoutPerCall = true
    )
    {
        using CancellationTokenSource timeoutCts = timeoutPerCall
            ? CreateTimeout(ctx) : CancellationTokenSource.CreateLinkedTokenSource(ctx);

        try
        {
            return await action(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (ctx.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return error($"Timeout while calling {url}");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            logger.LogDebug(ex, "Error calling {url}", url);

            return error($"Error calling {url} - {ex.Message}");
        }
    }

    private CancellationTokenSource CreateTimeout(CancellationToken ctx)
    {
        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ctx);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.CurrentValue.RequestTimeoutInSeconds)));

        return cts;
    }

    private async Task<HttpResponseMessage> Send(
        RegistryEndpoint endpoint,
        Func<HttpRequestMessage> createRequest,
        CancellationToken ctx
    )
    {
        RegistryCredential? credential = credentials.Find(endpoint.Registry, endpoint.RepositoryPath);
        RegistryTokenKey key = new(endpoint.ApiHost, endpoint.RepositoryPath, credential?.Identity);

        HttpResponseMessage response;

        using (HttpRequestMessage request = createRequest())
        {
            if (credential?.RegistryToken is { Length: > 0, } registryToken)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", registryToken);
            }
            else if (tokens.TryGet(key, out string? cachedToken))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cachedToken);
            }

            response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ctx);
        }

        // a registry token is used as is: there is nothing else to try
        if (response.StatusCode != HttpStatusCode.Unauthorized || credential?.RegistryToken is { Length: > 0, })
        {
            return response;
        }

        tokens.Remove(key);

        if (!WwwAuthenticateChallenge.TryParse(response, out WwwAuthenticateChallenge? challenge))
        {
            return response;
        }

        AuthenticationHeaderValue? authorization = null;

        if (challenge.IsBearer)
        {
            (string? token, TimeSpan? expiresIn) = await FetchToken(challenge, endpoint, credential, ctx);

            if (token is not null)
            {
                tokens.Set(key, token, expiresIn);
                authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        }
        else if (challenge.IsBasic && credential is { HasBasic: true, })
        {
            authorization = new AuthenticationHeaderValue("Basic", BasicParameter(credential));
        }

        if (authorization is null)
        {
            return response;
        }

        response.Dispose();

        using HttpRequestMessage retry = createRequest();
        retry.Headers.Authorization = authorization;

        return await httpClient.SendAsync(retry, HttpCompletionOption.ResponseHeadersRead, ctx);
    }

    // the Docker token auth flow; an IdentityToken is an OAuth refresh token (POST), otherwise a GET, with Basic
    // when there is a username / password, anonymous otherwise; the realm must be https
    private async Task<(string? Token, TimeSpan? ExpiresIn)> FetchToken(
        WwwAuthenticateChallenge challenge,
        RegistryEndpoint endpoint,
        RegistryCredential? credential,
        CancellationToken ctx
    )
    {
        if (!Uri.TryCreate(challenge.Realm, UriKind.Absolute, out Uri? realm) || realm.Scheme != Uri.UriSchemeHttps)
        {
            logger.LogDebug("Token realm of {endpoint} is missing or not https - {realm}", endpoint, challenge.Realm);
            return (null, null);
        }

        string scope = challenge.Scope ?? $"repository:{endpoint.RepositoryPath}:pull";
        HttpRequestMessage request;

        if (credential?.IdentityToken is { Length: > 0, } identityToken)
        {
            Dictionary<string, string> form = new()
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = identityToken,
                ["client_id"] = TokenClientId,
                ["scope"] = scope,
            };

            if (challenge.Service is not null)
            {
                form["service"] = challenge.Service;
            }

            request = new HttpRequestMessage(HttpMethod.Post, realm)
            {
                Content = new FormUrlEncodedContent(form),
            };
        }
        else
        {
            string query = $"scope={Uri.EscapeDataString(scope)}";

            if (challenge.Service is not null)
            {
                query = $"service={Uri.EscapeDataString(challenge.Service)}&{query}";
            }

            UriBuilder builder = new(realm)
            {
                Query = string.IsNullOrEmpty(realm.Query) ? query : $"{realm.Query.TrimStart('?')}&{query}",
            };
            request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);

            if (credential is { HasBasic: true, })
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", BasicParameter(credential));
            }
        }

        using (request)
        {
            using HttpResponseMessage response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                ctx
            );

            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug(
                    "Token request for {endpoint} ({credential}) returned {statusCode}",
                    endpoint,
                    credential?.Identity ?? "anonymous",
                    (int)response.StatusCode
                );

                return (null, null);
            }

            await using Stream content = await response.Content.ReadAsStreamAsync(ctx);
            RegistryTokenResponse? tokenResponse = await JsonSerializer.DeserializeAsync(
                content,
                ImageUpdatesJsonContext.Default.RegistryTokenResponse,
                ctx
            );

            string? token = !string.IsNullOrEmpty(tokenResponse?.Token) ? tokenResponse.Token
                : tokenResponse?.AccessToken;
            TimeSpan? expiresIn = tokenResponse?.ExpiresIn is > 0 ? TimeSpan.FromSeconds(tokenResponse.ExpiresIn.Value)
                : null;

            return (string.IsNullOrEmpty(token) ? null : token, expiresIn);
        }
    }

    private static string ManifestUrl(RegistryEndpoint endpoint, string reference) =>
        $"https://{endpoint.ApiHost}/v2/{endpoint.RepositoryPath}/manifests/{reference}";

    private static HttpRequestMessage ManifestRequest(HttpMethod method, string url)
    {
        HttpRequestMessage request = new(method, url);

        foreach (string mediaType in ManifestMediaTypes)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(mediaType));
        }

        return request;
    }

    private static Digest? GetDigestHeader(HttpResponseMessage response) =>
        response.Headers.TryGetValues(DigestHeader, out IEnumerable<string>? values) &&
        values.FirstOrDefault() is { Length: > 0, } value ? new Digest(value) : null;

    private static bool IsAttestation(ImageIndexEntry entry) =>
        (entry.Annotations?.TryGetValue(ReferenceTypeAnnotation, out string? type) == true &&
         type == AttestationManifest) ||
        (entry.Platform?.Os == UnknownPlatform && entry.Platform?.Architecture == UnknownPlatform);

    // Link: <url>; rel="next" - relative to the API host; a next page on another host is not followed
    private static (string? Url, bool IsRefused) GetNextPageUrl(HttpResponseMessage response, RegistryEndpoint endpoint)
    {
        if (!response.Headers.TryGetValues("Link", out IEnumerable<string>? values))
        {
            return (null, false);
        }

        foreach (string link in values.SelectMany(static x => x.Split(',')))
        {
            int start = link.IndexOf('<');
            int end = link.IndexOf('>');

            if (start < 0 || end <= start || !link[end..].Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Uri baseUri = new($"https://{endpoint.ApiHost}/");

            if (!Uri.TryCreate(baseUri, link[(start + 1)..end], out Uri? next) ||
                next.Scheme != Uri.UriSchemeHttps ||
                !string.Equals(next.Authority, baseUri.Authority, StringComparison.OrdinalIgnoreCase))
            {
                return (null, true);
            }

            return (next.ToString(), false);
        }

        return (null, false);
    }

    private static (RegistryResultStatus Status, string Message, TimeSpan? RetryAfter) Failure(
        HttpResponseMessage response,
        string url
    )
    {
        string message = $"{url} returned {(int)response.StatusCode} {response.ReasonPhrase}";

        return response.StatusCode switch
        {
            HttpStatusCode.NotFound => (RegistryResultStatus.NotFound, message, null),
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => (RegistryResultStatus.Unauthorized, message,
                null),
            HttpStatusCode.TooManyRequests => (RegistryResultStatus.RateLimited, message, response.GetRetryAfter()),
            _ => (RegistryResultStatus.Error, message, null),
        };
    }

    private static string BasicParameter(RegistryCredential credential) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credential.Username}:{credential.Password}"));
}

using Microsoft.Extensions.Options;
using System.Globalization;
using System.Net;
using System.Text.Json;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Abstractions;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Options;
using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Osv.Mappers;
using TrivyOperator.Dashboard.Infrastructure.Osv.Models;
using TrivyOperator.Dashboard.Infrastructure.Osv.Serializations;
using TrivyOperator.Dashboard.Infrastructure.Shared.Utils;

namespace TrivyOperator.Dashboard.Infrastructure.Osv.Services;

// failures are returned as results, not logged as errors - the user sees them in the dialog
// singleton (used by the advisory details service, which holds the in-flight requests) - so a named client per call
// checked 2026-12-17:
// - no api key, no stated rate limit
// - an unknown id is 404 ({"code":5,"message":"Vulnerability not found"}) - NotListed
// - a withdrawn advisory is 200, with withdrawn set - Ok (shown as withdrawn)
// - a record for another id than the requested one is an Error (not expected)
public class OsvClient(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<OsvOptions> options,
    ILogger<OsvClient> logger
) : IAdvisoryDetailsProvider
{
    public const string HttpClientName = "Osv";

    public async Task<VulnerabilitySourceResult<AdvisoryDetailsInfo>> GetAdvisory(
        VulnerabilityId id,
        CancellationToken ctx = default
    )
    {
        OsvOptions osvOptions = options.CurrentValue;

        if (!id.IsValid)
        {
            return Failed("Not a vulnerability id");
        }

        string url = $"{osvOptions.BaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(id.ToOsvId())}";

        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ctx);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, osvOptions.RequestTimeoutInSeconds)));

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, url);

            HttpClient httpClient = httpClientFactory.CreateClient(HttpClientName);
            using HttpResponseMessage response = await httpClient.SendAsync(request, timeoutCts.Token);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return VulnerabilitySourceResult<AdvisoryDetailsInfo>.NotListed(Timestamp.Now());
            }

            if (!response.IsSuccessStatusCode)
            {
                return Failed(response.ToOsvErrorMessage(id));
            }

            await using Stream content = await response.Content.ReadAsStreamAsync(timeoutCts.Token);
            OsvVulnerabilityResponse? osvResponse = await JsonSerializer.DeserializeAsync(
                content,
                OsvJsonContext.Default.OsvVulnerabilityResponse,
                timeoutCts.Token
            );

            if (osvResponse is null)
            {
                return Failed($"OSV.dev returned an empty or unexpected response for {id}");
            }

            AdvisoryDetailsInfo? info = osvResponse.ToDomain(id);

            return info is null ? Failed($"OSV.dev returned another record ({osvResponse.Id}) for {id}")
                : VulnerabilitySourceResult<AdvisoryDetailsInfo>.Ok(info, Timestamp.Now());
        }
        catch (OperationCanceledException) when (ctx.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Failed($"Timeout while calling OSV.dev for {id}");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            logger.LogDebug(ex, "Error fetching {vulnerabilityId} from OSV.dev", id.Value);

            return Failed($"Error calling OSV.dev for {id} - {ex.Message}");
        }
    }

    private static VulnerabilitySourceResult<AdvisoryDetailsInfo> Failed(string errorMessage) =>
        VulnerabilitySourceResult<AdvisoryDetailsInfo>.Failed(null, errorMessage, Timestamp.Now());
}

internal static class OsvIdExtensions
{
    // the prefixes whose ids OSV.dev keeps with a lowercase body (GHSA-xmrv-pmrh-hhx2, CGA-cp2m-4m66-fgvg)
    private static readonly string[] LowercaseBodyPrefixes = ["GHSA-", "CGA-",];

    // OSV.dev looks ids up case sensitively, and VulnerabilityId is uppercase - so the canonical form is restored for
    // the prefixes known to have a lowercase body; the others (GO, DLA, DSA, USN, RUSTSEC, PYSEC...) are uppercase
    // checked 2026-12-17: GHSA-XMRV-PMRH-HHX2 is 404, GHSA-xmrv-pmrh-hhx2 is 200
    public static string ToOsvId(this VulnerabilityId id)
    {
        foreach (string prefix in LowercaseBodyPrefixes)
        {
            if (id.Value.StartsWith(prefix, StringComparison.Ordinal))
            {
                return prefix + id.Value[prefix.Length..].ToLowerInvariant();
            }
        }

        return id.Value;
    }
}

internal static class OsvHttpResponseExtensions
{
    public static string ToOsvErrorMessage(this HttpResponseMessage response, VulnerabilityId id)
    {
        string status = $"{(int)response.StatusCode} {response.ReasonPhrase}";
        string retry = response.GetRetryAfter() is { } retryAfter
            ? $" - retry in {Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture)}s"
            : string.Empty;

        return response.StatusCode switch
        {
            HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable =>
                $"OSV.dev refused the request for {id} ({status}) - rate limited or busy{retry}",
            _ => $"OSV.dev returned {status} for {id}",
        };
    }
}

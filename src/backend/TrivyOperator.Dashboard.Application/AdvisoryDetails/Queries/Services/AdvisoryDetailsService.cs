using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Abstractions;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Models;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services;

// - only the vulnerability ids that are not CVEs (the CVEs have CVE Details), in the shape of an OSV id (letters,
//   digits and -._: , at most 64 chars) - anything else is not sent to the provider
// - only the subjects (the ids of the vulnerability reports of the current context) - not an open proxy to the
//   provider; without subjects (AdvisoryDetails:AllowAnyId) any id is looked up
// - the Debian temporary ids (TEMP-...) are NotListed without asking the provider - Debian keeps them internal
//   ("not for external reference"), OSV.dev does not have them
// - only Ok is cached, until the whole cache expires; NotListed and Error are not, so asking again retries
// - concurrent requests for the same id share one provider call
// singleton - it holds the in-flight calls
public class AdvisoryDetailsService(
    IAdvisoryDetailsSubjects? subjects,
    ICache<VulnerabilityId, VulnerabilitySourceResult<AdvisoryDetailsInfo>> cache,
    IAdvisoryDetailsProvider provider
) : QueryService, IAdvisoryDetailsService
{
    private const string CvePrefix = "CVE-";
    private const string DebianTemporaryPrefix = "TEMP-";
    private const int MaxIdLength = 64;

    private readonly
        ConcurrentDictionary<VulnerabilityId, Lazy<Task<VulnerabilitySourceResult<AdvisoryDetailsInfo>>>> inFlight =
            new();

    public async Task<AdvisoryDetailsResult> GetById(string id, CancellationToken ctx = default)
    {
        VulnerabilityId vulnerabilityId = new(id ?? string.Empty);

        if (!IsWellFormed(vulnerabilityId) || vulnerabilityId.Value.StartsWith(CvePrefix, StringComparison.Ordinal))
        {
            return AdvisoryDetailsResult.Of(AdvisoryDetailsLookupOutcomes.InvalidId);
        }

        if (subjects is not null && !await subjects.Contains(vulnerabilityId, ctx))
        {
            return AdvisoryDetailsResult.Of(AdvisoryDetailsLookupOutcomes.NotSubject);
        }

        if (vulnerabilityId.Value.StartsWith(DebianTemporaryPrefix, StringComparison.Ordinal))
        {
            return AdvisoryDetailsResult.Of(AdvisoryDetailsLookupOutcomes.NotListed);
        }

        if (cache.TryGetValue(vulnerabilityId, out VulnerabilitySourceResult<AdvisoryDetailsInfo>? cached))
        {
            return AdvisoryDetailsResult.Found(cached.ToAdvisoryDetailsDto(vulnerabilityId));
        }

        Lazy<Task<VulnerabilitySourceResult<AdvisoryDetailsInfo>>> call = inFlight.GetOrAdd(
            vulnerabilityId,
            key => new Lazy<Task<VulnerabilitySourceResult<AdvisoryDetailsInfo>>>(() => Fetch(key))
        );

        // the caller may give up (ctx); the shared call goes on for the others (bounded by the client timeout)
        VulnerabilitySourceResult<AdvisoryDetailsInfo> result = await call.Value.WaitAsync(ctx);

        return result.Status == VulnerabilitySourceStatuses.NotListed
            ? AdvisoryDetailsResult.Of(AdvisoryDetailsLookupOutcomes.NotListed)
            : AdvisoryDetailsResult.Found(result.ToAdvisoryDetailsDto(vulnerabilityId));
    }

    private static bool IsWellFormed(VulnerabilityId id)
    {
        if (!id.IsValid || id.Value.Length > MaxIdLength)
        {
            return false;
        }

        foreach (char c in id.Value)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.' or '_' or ':'))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<VulnerabilitySourceResult<AdvisoryDetailsInfo>> Fetch(VulnerabilityId id)
    {
        try
        {
            VulnerabilitySourceResult<AdvisoryDetailsInfo> result =
                await provider.GetAdvisory(id, CancellationToken.None);

            if (result.Status == VulnerabilitySourceStatuses.Ok)
            {
                cache[id] = result;
            }

            return result;
        }
        finally
        {
            // only this call can be in flight for the id - a new one is added only after this removal
            inFlight.TryRemove(id, out _);
        }
    }
}

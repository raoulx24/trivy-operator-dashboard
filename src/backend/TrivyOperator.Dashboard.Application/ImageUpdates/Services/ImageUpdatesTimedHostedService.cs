using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Models;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Services;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Services;

// each tick (or on a rebuild request, which makes every tag digest and tag list due):
// 1. subjects: the subjects of every context's namespaced vulnerability reports; a subject no longer seen is kept for
//    SubjectGraceInMinutes (ImageUpdateContextSubjects, read by the query service)
// 2. exclusions: the allow / deny lists on the source registry (on the target one for a repository mapped by
//    RepositoryMappings), the images referenced by digest only and the pre-releases (10.6.0-alpha.42:
//    ImageExclusionReason.PreRelease); excluded subjects are shown, but cause no registry call
// 3. check A: HEAD of the due tags; then the index of a tag whose digest is not the running one, once per index;
//    the tags that are not versions (latest, main, …) get check A only, every FloatingTagDigestTtlInMinutes
// 4. check B: the tag list of the due repositories (only those with a tag that is a version); the newer tags of each
//    tag of the repository are selected and the list is dropped
// 5. results for every subject, handed to the results processors (IImageUpdateResultsProcessor: the in-memory
//    results, the digest lifetimes); the entries no subject uses anymore are removed from every cache
// calls: at most MaxConcurrentRequests in parallel, MaxConcurrentRequestsPerRegistry per API host and
// MaxRequestsPerTick started per tick (A first, then the indexes, then B; the rest stays due, oldest first);
// a rate limited host is skipped until its Retry-After (or ErrorTtlInMinutes)
// next fetch: the TTL with +-10% jitter after a success (so refreshes spread out), ErrorTtlInMinutes or Retry-After
// after a failure, which keeps the previous digest / newer tags
// failures are logged once per API host per tick, with a sample message
public sealed class ImageUpdatesTimedHostedService(
    IRegistryClient client,
    IRegistryEndpointResolver endpointResolver,
    IImageUpdatesRefreshTrigger trigger,
    IDetailReferenceProvider<ImageUpdateSubject> subjectProvider,
    IOptionsMonitor<ImageUpdatesOptions> options,
    ICache<ContextName, ImageUpdateContextSubjects> contextSubjects,
    ICache<ImageTagKey, TagDigestFetch> tagDigests,
    ICache<Digest, IndexChildrenFetch> indexChildren,
    ICache<ImageRepositoryKey, TagListFetch> tagLists,
    ICache<ImageTagKey, NewerTagsFetch> newerTags,
    IEnumerable<IImageUpdateResultsProcessor> resultsProcessors,
    IJobStatusRegistry jobs,
    ILogger<ImageUpdatesTimedHostedService> logger
) : BackgroundService
{
    private const string JobName = "Image updates";

    // API host -> until when it is skipped (rate limited); kept across ticks
    private readonly ConcurrentDictionary<string, Timestamp> hostBackoff = new(StringComparer.Ordinal);
    private RegistryPatternList allowList = RegistryPatternList.Parse(null);

    private string? allowListText;
    private RegistryPatternList denyList = RegistryPatternList.Parse(null);
    private string? denyListText;
    private string? mappingsFingerprint;

    public override async Task StopAsync(CancellationToken ctx)
    {
        logger.LogInformation("Image Updates Timed Hosted Service is stopping.");
        await base.StopAsync(ctx);
        logger.LogInformation("Image Updates Timed Hosted Service stopped.");
    }

    protected override async Task ExecuteAsync(CancellationToken ctx)
    {
        logger.LogInformation("Image Updates Timed Hosted Service started.");

        jobs.Register(new JobDefinition(JobName, JobName, GetInterval()));

        while (!ctx.IsCancellationRequested)
        {
            bool rebuild;

            try
            {
                rebuild = await trigger.WaitAsync(GetInterval(), ctx);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await ProcessAsync(rebuild, ctx);
            }
            catch (OperationCanceledException) when (ctx.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error occurred while checking image updates - {exceptionMessage}", ex.Message);
                jobs.Failed(JobName, ex.Message, DateTime.UtcNow + GetInterval());
            }
        }
    }

    private TimeSpan GetInterval() =>
        TimeSpan.FromSeconds(Math.Max(1, options.CurrentValue.ProcessingIntervalInSeconds));

    private async Task ProcessAsync(bool rebuild, CancellationToken ctx)
    {
        ImageUpdatesOptions currentOptions = options.CurrentValue;
        Timestamp now = Timestamp.Now();

        jobs.Started(JobName);

        if (rebuild)
        {
            logger.LogInformation("Image updates rebuild requested - all tags and tag lists will be checked again.");
            MarkAllStale();
        }

        ClearRegistryDataOnMappingsChange();

        HashSet<ImageUpdateSubject> subjects = await UpdateContextSubjects(now, currentOptions, ctx);

        Dictionary<ImageUpdateSubject, ImageExclusionReason> excluded = [];
        List<ImageUpdateSubject> included = [];
        RefreshRegistryLists(currentOptions);

        foreach (ImageUpdateSubject subject in subjects)
        {
            if (GetExclusion(subject) is { } reason)
            {
                excluded[subject] = reason;
            }
            else
            {
                included.Add(subject);
            }
        }

        using Tick tick = new(currentOptions, hostBackoff, now);

        await CheckTagDigests(included, tick, ctx);
        await CheckIndexes(included, tick, ctx);
        await CheckTagLists(included, tick, ctx);

        await PublishResults(subjects, excluded, now, ctx);
        Cleanup(included);
        LogFailures(tick);

        string summary = $"{subjects.Count} images, {tick.Requests} requests, {tick.FailureCount} failed" +
                         (tick.BudgetReached ? ", request budget reached (the rest goes in the next runs)"
                             : string.Empty);

        jobs.Succeeded(JobName, summary, DateTime.UtcNow + GetInterval());
    }

    private void MarkAllStale()
    {
        foreach (ImageTagKey key in tagDigests.Keys.ToArray())
        {
            if (tagDigests.TryGetValue(key, out TagDigestFetch? fetch))
            {
                tagDigests[key] = fetch.MarkStale();
            }
        }

        foreach (ImageRepositoryKey key in tagLists.Keys.ToArray())
        {
            if (tagLists.TryGetValue(key, out TagListFetch? fetch))
            {
                tagLists[key] = fetch.MarkStale();
            }
        }
    }

    // the registry data fetched with other mappings came from other endpoints (another registry, another repository):
    // it is dropped, not kept up to its TTL (a day for the tag lists); the images are checked again within the
    // request budget. The first tick only records the mappings
    private void ClearRegistryDataOnMappingsChange()
    {
        string fingerprint = endpointResolver.MappingsFingerprint;

        if (mappingsFingerprint is not null && mappingsFingerprint != fingerprint)
        {
            logger.LogInformation(
                "Image updates - the mappings changed; the registry data is dropped and fetched again."
            );

            tagDigests.Clear();
            indexChildren.Clear();
            tagLists.Clear();
            newerTags.Clear();
        }

        mappingsFingerprint = fingerprint;
    }

    // the current subjects of each context get now; the others keep their last seen moment within the grace period
    // returns all the kept subjects, of every context
    private async Task<HashSet<ImageUpdateSubject>> UpdateContextSubjects(
        Timestamp now,
        ImageUpdatesOptions currentOptions,
        CancellationToken ctx
    )
    {
        IReadOnlyDictionary<ContextName, IReadOnlySet<ImageUpdateSubject>> current =
            await subjectProvider.GetReferencedIds(ctx);
        Timestamp cutoff = new(now.Value.AddMinutes(-Math.Max(0, currentOptions.SubjectGraceInMinutes)));
        HashSet<ImageUpdateSubject> all = [];

        foreach (ContextName context in current.Keys.Union(contextSubjects.Keys).ToArray())
        {
            Dictionary<ImageUpdateSubject, Timestamp> lastSeenAt = [];

            if (contextSubjects.TryGetValue(context, out ImageUpdateContextSubjects? previous))
            {
                foreach ((ImageUpdateSubject subject, Timestamp seenAt) in previous.LastSeenAt)
                {
                    if (seenAt >= cutoff)
                    {
                        lastSeenAt[subject] = seenAt;
                    }
                }
            }

            if (current.TryGetValue(context, out IReadOnlySet<ImageUpdateSubject>? seen))
            {
                foreach (ImageUpdateSubject subject in seen)
                {
                    lastSeenAt[subject] = now;
                }
            }

            if (lastSeenAt.Count == 0)
            {
                contextSubjects.TryRemove(context, out _);
                continue;
            }

            contextSubjects[context] = new ImageUpdateContextSubjects(lastSeenAt);
            all.UnionWith(lastSeenAt.Keys);
        }

        return all;
    }

    private void RefreshRegistryLists(ImageUpdatesOptions currentOptions)
    {
        if (currentOptions.RegistryAllowList != allowListText)
        {
            allowList = ParseList(currentOptions.RegistryAllowList, nameof(currentOptions.RegistryAllowList));
            allowListText = currentOptions.RegistryAllowList;
        }

        if (currentOptions.RegistryDenyList != denyListText)
        {
            denyList = ParseList(currentOptions.RegistryDenyList, nameof(currentOptions.RegistryDenyList));
            denyListText = currentOptions.RegistryDenyList;
        }
    }

    // checked at the start of the app too, so this is a list changed since then: every run fails until it is corrected
    // (the old list is not used instead: what the new one denies would be asked)
    private static RegistryPatternList ParseList(string? value, string optionName) =>
        RegistryPatternList.TryParse(value, out RegistryPatternList? list, out string? error) ? list
            : throw new InvalidOperationException($"ImageUpdates:{optionName}: {error}");

    // the lists apply to the registry in the reports, except for a repository mapped by RepositoryMappings: to the
    // registry it is checked at (a cached repository of a denied registry is checked upstream)
    private ImageExclusionReason? GetExclusion(ImageUpdateSubject subject)
    {
        RegistryEndpoint endpoint = endpointResolver.Resolve(subject.Repository);
        ImageRegistry registry = endpoint.IsRepositoryMapped ? new ImageRegistry(endpoint.Registry)
            : subject.Repository.Registry;

        if (denyList.Matches(registry))
        {
            return ImageExclusionReason.RegistryDenied;
        }

        if (!allowList.IsEmpty && !allowList.Matches(registry))
        {
            return ImageExclusionReason.RegistryNotAllowed;
        }

        if (subject.Tag is not { } tag)
        {
            return ImageExclusionReason.DigestOnly;
        }

        // a tag that is not a version (latest, main, …) is included: check A only (check B skips it)
        return TagVersion.TryParse(tag.Value, out TagVersion version) && version.IsPreRelease
            ? ImageExclusionReason.PreRelease : null;
    }

    // check A
    private Task CheckTagDigests(List<ImageUpdateSubject> included, Tick tick, CancellationToken ctx)
    {
        ImageTagKey[] due =
        [
            .. included.Select(static x => x.TagKey)
                .OfType<ImageTagKey>()
                .Distinct()
                .Select(key => (Key: key, Fetch: tagDigests.GetValueOrDefault(key)))
                .Where(x => x.Fetch is null || x.Fetch.IsDue(tick.Now))
                .OrderBy(static x => x.Fetch?.NextFetchAt.Value ?? DateTime.MinValue)
                .Select(static x => x.Key),
        ];

        return Run(
            due,
            static key => key.Repository,
            async (key, endpoint, token) =>
            {
                ManifestHeadResult result = await client.HeadManifest(endpoint, key.Tag, token);
                tagDigests.TryGetValue(key, out TagDigestFetch? previous);
                Timestamp fetchedAt = Timestamp.Now();

                tagDigests[key] = result.Status == RegistryResultStatus.Ok && result.Digest is { } digest
                    ? new TagDigestFetch(
                        key,
                        RegistryResultStatus.Ok,
                        digest,
                        IsIndexMediaType(result.MediaType),
                        null,
                        fetchedAt,
                        NextAfterSuccess(fetchedAt, GetTagDigestTtlInMinutes(key, tick.Options))
                    ) : new TagDigestFetch(
                        key,
                        result.Status,
                        previous?.Digest,
                        previous?.IsIndex ?? false,
                        result.Status == RegistryResultStatus.NotFound ? $"Tag {key} was not found in the registry"
                            : result.ErrorMessage ?? $"Unexpected {result.Status} response",
                        fetchedAt,
                        NextAfterFailure(fetchedAt, tick.Options, result.RetryAfter)
                    );

                return new RequestOutcome(1, result.Status, result.ErrorMessage, result.RetryAfter);
            },
            tick,
            ctx
        );
    }

    // check A, second step: the platform manifests of the indexes the running digests were not found as
    private Task CheckIndexes(List<ImageUpdateSubject> included, Tick tick, CancellationToken ctx)
    {
        Dictionary<Digest, ImageRepositoryKey> due = [];

        foreach (ImageUpdateSubject subject in included)
        {
            if (subject.TagKey is not { } key ||
                !tagDigests.TryGetValue(key, out TagDigestFetch? fetch) ||
                fetch is not { IsIndex: true, Digest: { } index, } ||
                index == subject.Digest ||
                due.ContainsKey(index))
            {
                continue;
            }

            if (!indexChildren.TryGetValue(index, out IndexChildrenFetch? children) || children.IsDue(tick.Now))
            {
                due[index] = subject.Repository;
            }
        }

        return Run(
            [.. due,],
            static x => x.Value,
            async (item, endpoint, token) =>
            {
                IndexChildrenResult result = await client.GetIndexChildren(endpoint, item.Key, token);
                Timestamp fetchedAt = Timestamp.Now();

                indexChildren[item.Key] = result.Status == RegistryResultStatus.Ok
                    ? new IndexChildrenFetch(item.Key, result.Children, null, fetchedAt) : new IndexChildrenFetch(
                        item.Key,
                        null,
                        result.ErrorMessage ?? $"Unexpected {result.Status} response",
                        NextAfterFailure(fetchedAt, tick.Options, result.RetryAfter)
                    );

                return new RequestOutcome(1, result.Status, result.ErrorMessage, result.RetryAfter);
            },
            tick,
            ctx
        );
    }

    // check B
    private Task CheckTagLists(List<ImageUpdateSubject> included, Tick tick, CancellationToken ctx)
    {
        Dictionary<ImageRepositoryKey, Dictionary<ImageTagKey, TagVersion>> versionsByRepository = [];

        foreach (ImageUpdateSubject subject in included)
        {
            if (subject.TagKey is not { } key || !TagVersion.TryParse(key.Tag.Value, out TagVersion version))
            {
                continue;
            }

            if (!versionsByRepository.TryGetValue(key.Repository, out Dictionary<ImageTagKey, TagVersion>? versions))
            {
                versions = [];
                versionsByRepository[key.Repository] = versions;
            }

            versions[key] = version;
        }

        (ImageRepositoryKey Key, Dictionary<ImageTagKey, TagVersion> Versions)[] due =
        [
            .. versionsByRepository.Select(x => (x.Key, Versions: x.Value, Fetch: tagLists.GetValueOrDefault(x.Key)))
                .Where(x => x.Fetch is null ||
                            x.Fetch.IsDue(tick.Now) ||
                            (x.Fetch.Status == RegistryResultStatus.Ok &&
                             x.Versions.Keys.Any(key => !newerTags.ContainsKey(key)))
                )
                .OrderBy(static x => x.Fetch?.NextFetchAt.Value ?? DateTime.MinValue)
                .Select(static x => (x.Key, x.Versions)),
        ];

        return Run(
            due,
            static x => x.Key,
            async (item, endpoint, token) =>
            {
                TagListResult result = await client.GetTags(
                    endpoint,
                    Math.Max(1, tick.Options.MaxTagsPerRepository),
                    token
                );
                tagLists.TryGetValue(item.Key, out TagListFetch? previous);
                Timestamp fetchedAt = Timestamp.Now();

                if (result.Status == RegistryResultStatus.Ok)
                {
                    foreach ((ImageTagKey key, TagVersion version) in item.Versions)
                    {
                        NewerTags selected = NewerTagSelector.Select(version, result.Tags);

                        newerTags[key] = new NewerTagsFetch(
                            key,
                            selected.Any ? NewerTagState.Available : result.Truncated ? NewerTagState.Incomplete
                            : NewerTagState.None,
                            selected,
                            fetchedAt
                        );
                    }

                    tagLists[item.Key] = new TagListFetch(
                        item.Key,
                        RegistryResultStatus.Ok,
                        result.Truncated,
                        null,
                        fetchedAt,
                        NextAfterSuccess(fetchedAt, tick.Options.TagListTtlInMinutes)
                    );
                }
                else
                {
                    tagLists[item.Key] = new TagListFetch(
                        item.Key,
                        result.Status,
                        previous?.Truncated ?? false,
                        result.ErrorMessage ?? $"Unexpected {result.Status} response",
                        fetchedAt,
                        NextAfterFailure(fetchedAt, tick.Options, result.RetryAfter)
                    );
                }

                return new RequestOutcome(
                    Math.Max(1, result.Pages),
                    result.Status,
                    result.ErrorMessage,
                    result.RetryAfter
                );
            },
            tick,
            ctx
        );
    }

    // runs the items with the concurrency limits and the request budget; an item that is not started stays due
    private async Task Run<TItem>(
        IReadOnlyList<TItem> items,
        Func<TItem, ImageRepositoryKey> repositoryOf,
        Func<TItem, RegistryEndpoint, CancellationToken, Task<RequestOutcome>> work,
        Tick tick,
        CancellationToken ctx
    )
    {
        if (items.Count == 0 || tick.BudgetReached)
        {
            return;
        }

        ParallelOptions parallelOptions = new()
        {
            MaxDegreeOfParallelism = Math.Max(1, tick.Options.MaxConcurrentRequests),
            CancellationToken = ctx,
        };

        await Parallel.ForEachAsync(
            items,
            parallelOptions,
            async (item, token) =>
            {
                RegistryEndpoint endpoint = endpointResolver.Resolve(repositoryOf(item));
                SemaphoreSlim hostGate = tick.GetHostGate(endpoint.ApiHost);

                await hostGate.WaitAsync(token);

                try
                {
                    // checked after the wait: the host may have been rate limited meanwhile
                    if (tick.IsBackedOff(endpoint.ApiHost) || !tick.TryStartRequest())
                    {
                        return;
                    }

                    RequestOutcome outcome = await work(item, endpoint, token);
                    tick.Record(endpoint.ApiHost, outcome, logger);
                }
                finally
                {
                    hostGate.Release();
                }
            }
        );
    }

    // the results of every kept subject, handed to every processor (in parallel, each one isolated: a failing one is
    // logged and the others go on)
    private async Task PublishResults(
        HashSet<ImageUpdateSubject> subjects,
        Dictionary<ImageUpdateSubject, ImageExclusionReason> excluded,
        Timestamp now,
        CancellationToken ctx
    )
    {
        Dictionary<Digest, IReadOnlySet<Digest>> resolvedChildren = [];
        ImageUpdateTickResults tickResults = new(
            now,
            ResolveResults(subjects, excluded, resolvedChildren),
            resolvedChildren
        );

        await Task.WhenAll(
            resultsProcessors.Select(async processor =>
                {
                    try
                    {
                        await processor.Process(tickResults, ctx);
                    }
                    catch (OperationCanceledException) when (ctx.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(
                            ex,
                            "Image updates - results processor {processor} failed: {exceptionMessage}",
                            processor.GetType().Name,
                            ex.Message
                        );
                    }
                }
            )
        );
    }

    private Dictionary<ImageUpdateSubject, ImageUpdateInfo> ResolveResults(
        HashSet<ImageUpdateSubject> subjects,
        Dictionary<ImageUpdateSubject, ImageExclusionReason> excluded,
        Dictionary<Digest, IReadOnlySet<Digest>> resolvedChildren
    )
    {
        Dictionary<ImageUpdateSubject, ImageUpdateInfo> results = new(subjects.Count);

        foreach (ImageUpdateSubject subject in subjects)
        {
            if (excluded.TryGetValue(subject, out ImageExclusionReason reason))
            {
                results[subject] = ImageUpdateInfo.Excluded(subject, reason);
                continue;
            }

            TagDigestFetch? tagDigest = null;
            IndexChildrenFetch? children = null;
            NewerTagsFetch? newer = null;
            TagListFetch? tagList = tagLists.GetValueOrDefault(subject.Repository);

            if (subject.TagKey is { } key)
            {
                tagDigest = tagDigests.GetValueOrDefault(key);
                newer = newerTags.GetValueOrDefault(key);

                if (tagDigest?.Digest is { } index)
                {
                    children = indexChildren.GetValueOrDefault(index);

                    if (children?.Children is { } fetched)
                    {
                        resolvedChildren[index] = fetched;
                    }
                }
            }

            results[subject] = ImageUpdateResolver.Resolve(subject, tagDigest, children, newer, tagList);
        }

        return results;
    }

    // removes the entries no kept subject uses anymore (the subjects carry the grace period)
    private void Cleanup(List<ImageUpdateSubject> included)
    {
        HashSet<ImageTagKey> tagKeys = [.. included.Select(static x => x.TagKey).OfType<ImageTagKey>(),];
        HashSet<ImageRepositoryKey> repositories = [.. included.Select(static x => x.Repository),];
        HashSet<Digest> indexes = [];

        foreach (ImageTagKey key in tagKeys)
        {
            if (tagDigests.TryGetValue(key, out TagDigestFetch? fetch) &&
                fetch is { IsIndex: true, Digest: { } index, })
            {
                indexes.Add(index);
            }
        }

        RemoveUnused(tagDigests, tagKeys);
        RemoveUnused(newerTags, tagKeys);
        RemoveUnused(tagLists, repositories);
        RemoveUnused(indexChildren, indexes);
    }

    private static void RemoveUnused<TKey, TValue>(ICache<TKey, TValue> cache, HashSet<TKey> used)
    {
        foreach (TKey key in cache.Keys.ToArray())
        {
            if (!used.Contains(key))
            {
                cache.TryRemove(key, out _);
            }
        }
    }

    private void LogFailures(Tick tick)
    {
        foreach ((string host, (int count, string? sample)) in tick.Failures)
        {
            logger.LogWarning(
                "Image updates - {count} calls to {host} failed, e.g. {sample}. They are retried after the error TTL.",
                count,
                host,
                sample
            );
        }
    }

    private static bool IsIndexMediaType(string? mediaType) =>
        mediaType is "application/vnd.oci.image.index.v1+json"
            or "application/vnd.docker.distribution.manifest.list.v2+json";

    // a floating tag (not a version: latest, main, …) moves more often than a version tag: its own, shorter TTL
    private static int GetTagDigestTtlInMinutes(ImageTagKey key, ImageUpdatesOptions currentOptions) =>
        TagVersion.TryParse(key.Tag.Value, out _) ? currentOptions.TagDigestTtlInMinutes
            : currentOptions.FloatingTagDigestTtlInMinutes;

    private static Timestamp NextAfterSuccess(Timestamp fetchedAt, int ttlInMinutes) =>
        new(fetchedAt.Value.AddMinutes(Math.Max(1, ttlInMinutes) * (0.9 + (Random.Shared.NextDouble() * 0.2))));

    private static Timestamp NextAfterFailure(
        Timestamp fetchedAt,
        ImageUpdatesOptions currentOptions,
        TimeSpan? retryAfter
    ) =>
        new(fetchedAt.Value.Add(retryAfter ?? TimeSpan.FromMinutes(Math.Max(1, currentOptions.ErrorTtlInMinutes))));

    private sealed record RequestOutcome(
        int Requests,
        RegistryResultStatus Status,
        string? ErrorMessage,
        TimeSpan? RetryAfter
    );

    // the state of one tick: options, budget, host gates, backoff and failures
    private sealed class Tick(
        ImageUpdatesOptions options,
        ConcurrentDictionary<string, Timestamp> hostBackoff,
        Timestamp now
    ) : IDisposable
    {
        private readonly ConcurrentDictionary<string, (int Count, string? Sample)> failures = new(
            StringComparer.Ordinal
        );

        private readonly ConcurrentDictionary<string, SemaphoreSlim> hostGates = new(StringComparer.Ordinal);
        private int failureCount;
        private int remaining = Math.Max(1, options.MaxRequestsPerTick);
        private int requests;

        public ImageUpdatesOptions Options { get; } = options;
        public Timestamp Now { get; } = now;
        public int Requests => Volatile.Read(ref requests);
        public int FailureCount => Volatile.Read(ref failureCount);
        public bool BudgetReached => Volatile.Read(ref remaining) <= 0;
        public IReadOnlyDictionary<string, (int Count, string? Sample)> Failures => failures;

        public void Dispose()
        {
            foreach (SemaphoreSlim gate in hostGates.Values)
            {
                gate.Dispose();
            }
        }

        public SemaphoreSlim GetHostGate(string host) =>
            hostGates.GetOrAdd(host, _ => new SemaphoreSlim(Math.Max(1, Options.MaxConcurrentRequestsPerRegistry)));

        public bool IsBackedOff(string host)
        {
            if (!hostBackoff.TryGetValue(host, out Timestamp until))
            {
                return false;
            }

            if (Timestamp.Now() < until)
            {
                return true;
            }

            hostBackoff.TryRemove(host, out _);

            return false;
        }

        // one request is taken when the call starts; the extra ones (tag list pages) are taken in Record
        public bool TryStartRequest()
        {
            while (true)
            {
                int current = Volatile.Read(ref remaining);

                if (current <= 0)
                {
                    return false;
                }

                if (Interlocked.CompareExchange(ref remaining, current - 1, current) == current)
                {
                    return true;
                }
            }
        }

        public void Record(string host, RequestOutcome outcome, ILogger logger)
        {
            Interlocked.Add(ref requests, outcome.Requests);
            Interlocked.Add(ref remaining, -(outcome.Requests - 1));

            switch (outcome.Status)
            {
                case RegistryResultStatus.Ok:
                case RegistryResultStatus.NotFound:
                    return;

                case RegistryResultStatus.RateLimited:
                    TimeSpan delay = outcome.RetryAfter ?? TimeSpan.FromMinutes(Math.Max(1, Options.ErrorTtlInMinutes));
                    Timestamp until = new(DateTime.UtcNow.Add(delay));

                    if (hostBackoff.TryAdd(host, until))
                    {
                        logger.LogWarning(
                            "Image updates - {host} is rate limiting; it is skipped until {until}.",
                            host,
                            until
                        );
                    }

                    break;
            }

            Interlocked.Increment(ref failureCount);
            failures.AddOrUpdate(
                host,
                _ => (1, outcome.ErrorMessage),
                (_, previous) => (previous.Count + 1, previous.Sample ?? outcome.ErrorMessage)
            );
        }
    }
}

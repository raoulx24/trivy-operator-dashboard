using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Options;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Models;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.DigestLifetimes.Services;

// each tick removes the digest lifetimes no source saw for more than RetentionInDays (0 disables it): the latest of the
// cluster last seen and every registry last seen; never removed, whatever their age:
// - the digests of the current vulnerability reports (a running digest whose report was not rescanned for that long
//   keeps its first seen moment)
// - the indexes one of whose platform manifests runs (they link the running digest to its upstream build)
// - the first tick is one interval after the start, so the initial events have recorded the digests in use
public sealed class DigestLifetimeRetentionTimedHostedService(
    IOptionsMonitor<DigestLifetimeOptions> options,
    IDigestLifetimeStore store,
    IResourceProvider<VulnerabilityReportSlim, Digest> vulnerabilityReports,
    IJobStatusRegistry jobs,
    ILogger<DigestLifetimeRetentionTimedHostedService> logger
) : BackgroundService
{
    private const string JobName = "Digest lifetimes retention";

    public override async Task StopAsync(CancellationToken ctx)
    {
        logger.LogInformation("Digest Lifetime Retention Timed Hosted Service is stopping.");
        await base.StopAsync(ctx);
        logger.LogInformation("Digest Lifetime Retention Timed Hosted Service stopped.");
    }

    protected override async Task ExecuteAsync(CancellationToken ctx)
    {
        logger.LogInformation("Digest Lifetime Retention Timed Hosted Service started.");

        jobs.Register(new JobDefinition(JobName, JobName, GetInterval()));

        while (!ctx.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(GetInterval(), ctx);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await Process(ctx);
            }
            catch (OperationCanceledException) when (ctx.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error occurred while digest lifetimes retention - {exceptionMessage}", ex.Message);
                jobs.Failed(JobName, ex.Message, DateTime.UtcNow + GetInterval());
            }
        }
    }

    private TimeSpan GetInterval() =>
        TimeSpan.FromMinutes(Math.Max(1, options.CurrentValue.RetentionRunIntervalInMinutes));

    private async Task Process(CancellationToken ctx)
    {
        int retentionInDays = options.CurrentValue.RetentionInDays;

        if (retentionInDays <= 0)
        {
            jobs.Skipped(JobName, "The removal is off (RetentionInDays is 0)");
            return;
        }

        jobs.Started(JobName);

        Timestamp cutoff = new(DateTime.UtcNow.AddDays(-retentionInDays));

        // the lifetimes are read before the reports: a digest that starts running in between is in the reports
        IReadOnlyDictionary<Digest, DigestLifetime> lifetimes = await store.GetAllAsync(ctx);
        HashSet<Digest> running =
            [.. (await vulnerabilityReports.GetResources(ctx)).Select(static x => x.ImageDigest),];

        Digest[] expired =
        [
            .. lifetimes.Values
                .Where(x => (x.LastSeenAt is not { } last || last < cutoff) &&
                            !running.Contains(x.Digest) &&
                            !x.Manifests.Any(running.Contains)
                )
                .Select(static x => x.Digest),
        ];

        int removed = await store.DeleteAsync(expired, ctx);

        if (removed > 0)
        {
            logger.LogInformation(
                "Digest lifetimes retention - {removed} digests not seen since {cutoff} removed",
                removed,
                cutoff
            );
        }

        jobs.Succeeded(
            JobName,
            removed > 0 ? $"{removed} removed" : "nothing to remove",
            DateTime.UtcNow + GetInterval()
        );
    }
}

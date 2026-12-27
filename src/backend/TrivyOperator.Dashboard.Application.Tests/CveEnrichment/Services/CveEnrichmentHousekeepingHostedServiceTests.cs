using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveEnrichment.Options;
using TrivyOperator.Dashboard.Application.CveEnrichment.Services;
using TrivyOperator.Dashboard.Application.Shared.CveSubjects.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Application.Tests.CveEnrichment.Services;

public sealed class CveEnrichmentHousekeepingHostedServiceTests
{
    // the first run is one interval after the start: before it, the reports may not be loaded yet
    [Fact]
    public async Task Cve_that_is_in_no_report_is_dropped()
    {
        CveId used = new("CVE-2026-0001");
        CveId unused = new("CVE-2026-0002");
        TestCache<CveId, CveInfo> infos = new() { [used] = CveInfo.Empty(used), [unused] = CveInfo.Empty(unused), };
        ICveSubjects subjects = Substitute.For<ICveSubjects>();
        subjects.Contains(used).Returns(true);
        IOptionsMonitor<CveEnrichmentOptions> options = Substitute.For<IOptionsMonitor<CveEnrichmentOptions>>();
        options.CurrentValue.Returns(new CveEnrichmentOptions { HousekeepingIntervalInSeconds = 300, });
        LoopClock clock = new();
        using CveEnrichmentHousekeepingHostedService service = new(
            options,
            subjects,
            infos,
            clock,
            NullLogger<CveEnrichmentHousekeepingHostedService>.Instance
        );

        await service.StartAsync(TestContext.Current.CancellationToken);
        await clock.UntilWaiting();
        Assert.Equal((2, TimeSpan.FromMinutes(5)), (infos.Count, clock.LastDelay));

        await clock.Step();
        Assert.Equal([used,], infos.Keys);

        await service.StopAsync(CancellationToken.None);
    }
}
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveEnrichment.Services;
using TrivyOperator.Dashboard.Application.Shared.CveSubjects.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.CveEnrichment.Services;

// three jobs write their part of the same CVE, at the same time
public sealed class CveInfoCacheExtensionsTests
{
    private static readonly CveId Id = new("CVE-2026-0001");

    private static readonly VulnerabilitySourceResult<KevEntry> Kev =
        VulnerabilitySourceResult<KevEntry>.NotListed(TestReports.Moment);

    private static readonly VulnerabilitySourceResult<EpssScore> Epss =
        VulnerabilitySourceResult<EpssScore>.NotListed(TestReports.Moment);

    private readonly TestCache<CveId, CveInfo> cache = new();
    private readonly ICveSubjects subjects = Substitute.For<ICveSubjects>();

    public CveInfoCacheExtensionsTests()
    {
        subjects.Contains(Id).Returns(true);
    }

    [Fact]
    public void First_source_creates_the_entry()
    {
        Assert.True(cache.UpdatePart(subjects, Id, x => x with { Kev = Kev, }));

        Assert.Equal(new CveInfo(Id, Kev, null, null), cache[Id]);
    }

    [Fact]
    public void Source_updates_only_its_part()
    {
        cache[Id] = new CveInfo(Id, Kev, null, null);

        Assert.True(cache.UpdatePart(subjects, Id, x => x with { Epss = Epss, }));

        Assert.Equal(new CveInfo(Id, Kev, Epss, null), cache[Id]);
    }

    [Fact]
    public void Same_value_is_no_update()
    {
        cache[Id] = new CveInfo(Id, Kev, null, null);

        Assert.False(cache.UpdatePart(subjects, Id, x => x with { Kev = Kev, }));
    }

    // no report has the CVE any more: a late answer must not bring it back
    [Fact]
    public void Cve_that_is_not_in_the_reports_is_not_stored()
    {
        CveId other = new("CVE-2026-0002");

        Assert.False(cache.UpdatePart(subjects, other, x => x with { Kev = Kev, }));

        Assert.Empty(cache);
    }

    [Fact]
    public void Two_sources_that_create_the_entry_at_once_are_both_kept()
    {
        cache.UpdatePart(subjects, Id, x => WhileAnotherSourceWrites(x, new CveInfo(Id, Kev, null, null)));

        Assert.Equal(new CveInfo(Id, Kev, Epss, null), cache[Id]);
    }

    [Fact]
    public void Two_sources_that_update_the_entry_at_once_are_both_kept()
    {
        cache[Id] = CveInfo.Empty(Id);

        cache.UpdatePart(subjects, Id, x => WhileAnotherSourceWrites(x, new CveInfo(Id, Kev, null, null)));

        Assert.Equal(new CveInfo(Id, Kev, Epss, null), cache[Id]);
    }

    // the other source writes between the read and the write of this one, only the first time
    private CveInfo WhileAnotherSourceWrites(CveInfo current, CveInfo written)
    {
        if (current.Kev is null)
        {
            cache[Id] = written;
        }

        return current with { Epss = Epss, };
    }
}
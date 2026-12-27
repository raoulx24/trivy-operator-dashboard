using NSubstitute;
using TrivyOperator.Dashboard.Api.Home.Controllers;
using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Composition.Tests.Api.Home.Controllers;

// what the services get for the text of the address
public sealed class HomeControllerTests
{
    private readonly HomeController controller;
    private readonly IHomeSearchService search = Substitute.For<IHomeSearchService>();
    private readonly IHomeService service = Substitute.For<IHomeService>();

    public HomeControllerTests()
    {
        controller = new HomeController(service, search, Substitute.For<IHomeTimelineService>());
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, 20)]
    [InlineData(-1, 1)]
    [InlineData(0, 1)]
    [InlineData(500, 500)]
    [InlineData(501, 500)]
    public async Task Limit_is_kept_in_its_range(int? limit, int expected)
    {
        await controller.GetNewFixes(null, null, null, limit, Ctx);

        Assert.Equal(expected, Filter().Limit);
    }

    [Fact]
    public async Task Window_is_a_day_when_nothing_is_asked()
    {
        DateTime before = DateTime.UtcNow;
        await controller.GetNewFixes(null, null, null, null, Ctx);

        HomeFilter filter = Filter();
        Assert.InRange(filter.Since, before.AddDays(-1), DateTime.UtcNow.AddDays(-1));
        Assert.Equal(DateTimeKind.Utc, filter.Since.Kind);
        Assert.Equal((null, null, true), (filter.SeverityIds, filter.Namespaces, filter.ActiveImagesOnly));
    }

    // without an offset, the time is UTC, whatever the time zone of the server
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public async Task Start_of_the_window_is_utc(DateTimeKind kind)
    {
        DateTime since = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        DateTime asked = kind == DateTimeKind.Local ? since.ToLocalTime() : DateTime.SpecifyKind(since, kind);

        await controller.GetNewFixes(asked, null, null, null, Ctx);

        Assert.Equal((since, DateTimeKind.Utc), (Filter().Since, Filter().Since.Kind));
    }

    [Fact]
    public async Task Empty_namespaces_are_left_out()
    {
        await controller.GetNewFixes(null, [0, 2,], ["team-a", "", " ",], null, Ctx);

        Assert.Equal(["team-a",], Filter().Namespaces!);
        Assert.Equal([0, 2,], Filter().SeverityIds!);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(-0.5, 0.0)]
    [InlineData(0.5, 0.5)]
    [InlineData(2.0, 1.0)]
    public async Task Epss_is_kept_in_its_range(double? minEpss, double? expected)
    {
        await controller.GetReachEpss(null, null, null, minEpss, Ctx);

        await service.Received(1).GetReachEpss(Arg.Any<HomeFilter>(), expected, Ctx);
    }

    [Fact]
    public async Task Missing_text_is_empty()
    {
        await controller.FindVulnerability(null, null, null, Ctx);
        await controller.GetComplianceWorstControls(null, null, Ctx);

        await search.Received(1).FindVulnerability(string.Empty, Arg.Any<HomeFilter>(), Ctx);
        // this list is short
        await service.Received(1).GetComplianceWorstControls(string.Empty, Arg.Is<HomeFilter>(x => x.Limit == 5), Ctx);
    }

    private HomeFilter Filter() =>
        Assert.Single(service.ReceivedCalls()).GetArguments().OfType<HomeFilter>().Single();
}
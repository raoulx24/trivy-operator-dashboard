using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using NSubstitute;
using TrivyOperator.Dashboard.Api.ScanOnDemand.Controllers;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Queries.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Models;

namespace TrivyOperator.Dashboard.Composition.Tests.Api.ScanOnDemand.Controllers;

public sealed class ScanOnDemandControllerTests
{
    private const string Id = "made-up";
    private readonly ScanOnDemandController controller;
    private readonly IScanOnDemandQueryService service = Substitute.For<IScanOnDemandQueryService>();

    public ScanOnDemandControllerTests()
    {
        service.IsEnabled.Returns(true);
        controller = new ScanOnDemandController(service);
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nothing_is_done_while_it_is_off()
    {
        service.IsEnabled.Returns(false);
        service.UnavailableReason.Returns("made-up reason");
        IActionResult[] results =
        [
            await controller.Submit(null, Ctx),
            await controller.GetScans(Ctx),
            await controller.GetScan(Id, Ctx),
            await controller.CancelScan(Id, Ctx),
            await controller.DeleteScan(Id, Ctx),
            await controller.GetResult(Id, Ctx),
            await controller.GetResultCycloneDx(Id, Ctx),
            await controller.GetResultSpdx(Id, Ctx),
            await controller.DeleteResult(Id, Ctx),
        ];

        Assert.All(results, x => Assert.Equal((404, "made-up reason"), Answer(x)));
        Assert.All(service.ReceivedCalls(), x => Assert.StartsWith("get_", x.GetMethodInfo().Name));
    }

    [Fact]
    public async Task Missing_or_unknown_things_are_not_found()
    {
        Assert.Equal(400, Answer(await controller.Submit(null, Ctx)).Status);
        service.GetScanAsync(Id, Ctx).Returns((OnDemandScanDto?)null);
        Assert.Equal(404, Answer(await controller.GetScan(Id, Ctx)).Status);
        service.GetResultAsync(Id, Ctx).Returns((OnDemandScanResultDto?)null);
        Assert.Equal(404, Answer(await controller.GetResult(Id, Ctx)).Status);
        service.GetResultCycloneDxAsync(Id, Ctx).Returns((CycloneDxBom?)null);
        Assert.Equal(404, Answer(await controller.GetResultCycloneDx(Id, Ctx)).Status);
        service.GetResultSpdxAsync(Id, Ctx).Returns((SpdxBom?)null);
        Assert.Equal(404, Answer(await controller.GetResultSpdx(Id, Ctx)).Status);
    }

    [Theory]
    [InlineData(ScanCancelResult.Accepted, 202)]
    [InlineData(ScanCancelResult.AlreadyFinished, 409)]
    [InlineData(ScanCancelResult.NotFound, 404)]
    public async Task Cancel_tells_what_happened(ScanCancelResult result, int status)
    {
        service.CancelScanAsync(Id, Ctx).Returns(result);

        Assert.Equal(status, Answer(await controller.CancelScan(Id, Ctx)).Status);
    }

    [Theory]
    [InlineData(ScanDeleteResult.Deleted, 204)]
    [InlineData(ScanDeleteResult.NotFinished, 409)]
    [InlineData(ScanDeleteResult.NotFound, 404)]
    public async Task Delete_tells_what_happened(ScanDeleteResult result, int status)
    {
        service.DeleteScanAsync(Id, Ctx).Returns(result);

        Assert.Equal(status, Answer(await controller.DeleteScan(Id, Ctx)).Status);
    }

    private static (int? Status, string? Detail) Answer(IActionResult result) =>
        (((IStatusCodeActionResult)result).StatusCode,
            ((result as ObjectResult)?.Value as ProblemDetails)?.Detail);
}
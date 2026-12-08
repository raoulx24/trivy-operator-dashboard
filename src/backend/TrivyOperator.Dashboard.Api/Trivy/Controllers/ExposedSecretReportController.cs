using Microsoft.AspNetCore.Mvc;
using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ExposedSecretReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

namespace TrivyOperator.Dashboard.Api.Trivy.Controllers;

[ApiController]
[Route("api/exposed-secret-reports")]
public class ExposedSecretReportsController(IExposedSecretReportService exposedSecretReportService) : ControllerBase
{
    [HttpGet(Name = "GetExposedSecretReportDtos")]
    [ProducesResponseType(typeof(IEnumerable<ExposedSecretReportDto>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> Get([FromQuery] string? namespaceName) =>
        Ok(await exposedSecretReportService.GetExposedSecretReportDtos(namespaceName, HttpContext.RequestAborted));

    [HttpGet("{uid}", Name = "GetExposedSecretReportDtoByUid")]
    [ProducesResponseType(typeof(ExposedSecretReportDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetByUid(string? uid)
    {
        if (string.IsNullOrEmpty(uid))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid request",
                detail: "A uid must be provided"
            );
        }

        ExposedSecretReportDto? exposedSecretReportDto =
            await exposedSecretReportService.GetExposedSecretReportDtoByUid(uid, HttpContext.RequestAborted);

        return exposedSecretReportDto is null ? Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Exposed secret report not found"
        ) : Ok(exposedSecretReportDto);
    }

    [HttpGet("denormalized", Name = "GetExposedSecretReportDenormalizedDtos")]
    [ProducesResponseType(
        typeof(IEnumerable<ExposedSecretReportDenormalizedDto>),
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetDenormalized([FromQuery] string? namespaceName) =>
        Ok(
            await exposedSecretReportService.GetExposedSecretReportDenormalizedDtos(
                namespaceName,
                HttpContext.RequestAborted
            )
        );

    [HttpGet("grouped-by-image", Name = "GetExposedSecretReportImageDtos")]
    [ProducesResponseType(
        typeof(IEnumerable<ExposedSecretReportImageDto>),
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetGroupedByImage(
        [FromQuery] string[]? namespaceNames,
        [FromQuery] string? excludedSeverities,
        CancellationToken ctx
    )
    {
        QueryResponse<TrivyReportFilter> filter = TrivyReportFilter.Create(namespaceNames, excludedSeverities);

        return filter.Error is null
            ? Ok(await exposedSecretReportService.GetExposedSecretReportImageDtos(filter.Payload, ctx)) : Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid request",
                detail: filter.Error
            );
    }

    [HttpGet("grouped-by-image/minimal", Name = "GetExposedSecretReportImageMinimalDtos")]
    [ProducesResponseType(
        typeof(IEnumerable<ExposedSecretReportImageMinimalDto>),
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetGroupedByImageMinimal(CancellationToken ctx) =>
        Ok(await exposedSecretReportService.GetExposedSecretReportImageMinimalDtos(ctx));

    [HttpGet("grouped-by-image/{digest}", Name = "GetExposedSecretReportImageDtoByDigest")]
    [ProducesResponseType(typeof(ExposedSecretReportImageDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetGroupedByImageByDigest(string digest, CancellationToken ctx)
    {
        ExposedSecretReportImageDto? dto =
            await exposedSecretReportService.GetExposedSecretReportImageDtoByDigest(digest, ctx);

        return dto is null ? Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Exposed secret report not found"
        ) : Ok(dto);
    }

    [HttpGet("active-namespaces", Name = "GetExposedSecretReportActiveNamespaces")]
    [ProducesResponseType(typeof(string[]), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetActiveNamespaces(CancellationToken ctx) =>
        Ok(await exposedSecretReportService.GetActiveNamespaces(ctx));
}

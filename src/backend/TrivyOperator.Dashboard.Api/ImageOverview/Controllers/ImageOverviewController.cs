using Microsoft.AspNetCore.Mvc;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Api.ImageOverview.Controllers;

[ApiController]
[Route("api/image-overview")]
public class ImageOverviewController(IImageOverviewService imageOverviewService) : ControllerBase
{
    [HttpGet("digest", Name = "GetImageOverviewByDigestNamespace")]
    [ProducesResponseType(typeof(ImageOverviewDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetByDigestNamespace(
        [FromQuery] string digest,
        [FromQuery] string? namespaceName,
        CancellationToken ct)
    {
        ImageOverviewDto? imageOverviewDto = await imageOverviewService.GetImageOverview(digest, namespaceName, ct);

        return imageOverviewDto is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Image overview not found")
            : Ok(imageOverviewDto);
    }

    [HttpGet("digest/check", Name = "CheckIfImageOverviewExistsByDigestNamespace")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> CheckIfImageOverviewExists([FromQuery] string digest, CancellationToken ct)
    {
        bool result = await imageOverviewService.ImageOverviewExists(digest, ct);

        return result
            ? Ok()
            : Problem(statusCode: StatusCodes.Status404NotFound, title: "Image overview not found");
    }
}

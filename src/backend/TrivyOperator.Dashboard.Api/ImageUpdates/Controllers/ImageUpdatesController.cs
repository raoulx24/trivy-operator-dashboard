using Microsoft.AspNetCore.Mvc;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Api.ImageUpdates.Controllers;

[ApiController]
[Route("api/image-updates")]
public class ImageUpdatesController(IImageUpdatesService imageUpdatesService) : ControllerBase
{
    [HttpGet(Name = "GetImageUpdates")]
    [ProducesResponseType(typeof(IReadOnlyList<ImageUpdateInfoDto>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetAll(CancellationToken ctx) => Ok(await imageUpdatesService.GetAll(ctx));

    [HttpGet("digest/{digest}", Name = "GetImageUpdatesByDigest")]
    [ProducesResponseType(typeof(IReadOnlyList<ImageUpdateInfoDto>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetByDigest(string digest, CancellationToken ctx) =>
        Ok(await imageUpdatesService.GetByDigest(digest, ctx));

    [HttpGet("tag-builds", Name = "GetImageTagBuilds")]
    [ProducesResponseType(typeof(ImageTagBuildsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetTagBuilds(
        [FromQuery] string registry,
        [FromQuery] string repository,
        [FromQuery] string tag,
        CancellationToken ctx
    ) =>
        Ok(await imageUpdatesService.GetTagBuilds(registry, repository, tag, ctx));

    [HttpPost("rebuild", Name = "RebuildImageUpdates")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public IActionResult Rebuild()
    {
        imageUpdatesService.RequestRebuild();

        return Accepted();
    }
}

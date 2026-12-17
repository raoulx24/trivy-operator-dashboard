using Microsoft.AspNetCore.Mvc;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Models;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Api.AdvisoryDetails.Controllers;

// the public record of a vulnerability id that is not a CVE (GHSA, GO, DLA...), from OSV.dev; the CVEs are in
// api/cve-details
[ApiController]
[Route("api/advisory-details")]
public class AdvisoryDetailsController(IAdvisoryDetailsService advisoryDetailsService) : ControllerBase
{
    // 200 - also when the provider could not be asked (rate limited, timeout...) - status Error, see errorMessage
    // 400 - not an advisory id (empty, malformed, or a CVE)
    // 404 - not in the current vulnerability reports, unknown to the provider (also the Debian TEMP- ids), or advisory
    //       details lookups disabled (see detail)
    [HttpGet("{id}", Name = "GetAdvisoryDetailsById")]
    [ProducesResponseType(typeof(AdvisoryDetailsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetById(string id, CancellationToken ctx)
    {
        AdvisoryDetailsResult result = await advisoryDetailsService.GetById(id, ctx);
        AdvisoryDetailsLookupOutcome outcome = result.Outcome;
        string normalizedId = id.Trim().ToUpperInvariant();

        if (outcome == AdvisoryDetailsLookupOutcomes.Found && result.Advisory is not null)
        {
            return Ok(result.Advisory);
        }

        if (outcome == AdvisoryDetailsLookupOutcomes.InvalidId)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid advisory id",
                detail:
                "Expected an advisory id that is not a CVE (e.g. GHSA-..., GO-..., DLA-...) - letters, digits and -._: , at most 64 characters."
            );
        }

        if (outcome == AdvisoryDetailsLookupOutcomes.NotSubject)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Advisory not found",
                detail: $"{normalizedId} is not in the current vulnerability reports."
            );
        }

        if (outcome == AdvisoryDetailsLookupOutcomes.NotListed)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Advisory details not found",
                detail: normalizedId.StartsWith("TEMP-", StringComparison.Ordinal)
                    ? $"{normalizedId} is a Debian temporary id - it has no public record; see the Trivy page."
                    : $"OSV.dev has no record of {normalizedId} (yet)."
            );
        }

        if (outcome == AdvisoryDetailsLookupOutcomes.Disabled)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Advisory details lookups are disabled",
                detail: "Advisory details lookups are disabled, or no vulnerability reports are enabled."
            );
        }

        return Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Unexpected advisory details lookup outcome",
            detail: outcome.Value
        );
    }
}

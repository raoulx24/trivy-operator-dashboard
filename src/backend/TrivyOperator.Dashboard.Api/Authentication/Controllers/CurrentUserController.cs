using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TrivyOperator.Dashboard.Application.Authentication.Queries.Models;
using TrivyOperator.Dashboard.Application.Authentication.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Api.Authentication.Controllers;

// anonymous: answers also when nobody is signed in (isAuthenticated = false) or authentication is off
// (isAuthenticationEnabled = false)
[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public class CurrentUserController(ICurrentUserService service) : ControllerBase
{
    [HttpGet("me", Name = "GetCurrentUser")]
    [ProducesResponseType(typeof(CurrentUserDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public IActionResult GetCurrentUser() => Ok(service.GetCurrentUser());
}

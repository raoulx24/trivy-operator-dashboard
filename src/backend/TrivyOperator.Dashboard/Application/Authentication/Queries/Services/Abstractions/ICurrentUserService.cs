using TrivyOperator.Dashboard.Application.Authentication.Queries.Models;

namespace TrivyOperator.Dashboard.Application.Authentication.Queries.Services.Abstractions;

public interface ICurrentUserService
{
    CurrentUserDto GetCurrentUser();
}

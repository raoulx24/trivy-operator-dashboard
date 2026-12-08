using TrivyOperator.Dashboard.Application.Authentication.Abstractions;
using TrivyOperator.Dashboard.Application.Authentication.Queries.Models;
using TrivyOperator.Dashboard.Application.Authentication.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Application.Authentication.Queries.Services;

public class CurrentUserService(ICurrentUser currentUser) : ICurrentUserService
{
    public CurrentUserDto GetCurrentUser() =>
        new()
        {
            IsAuthenticationEnabled = currentUser.IsAuthenticationEnabled,
            IsAuthenticated = currentUser.IsAuthenticated,
            Name = currentUser.Name,
            DisplayName = currentUser.DisplayName,
            Roles = [.. currentUser.Roles,],
        };
}

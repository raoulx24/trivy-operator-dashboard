namespace TrivyOperator.Dashboard.Application.Authentication.Queries.Models;

// who am I, for the UI; no id and no groups (the UI does not need them)
public sealed record CurrentUserDto
{
    public bool IsAuthenticationEnabled { get; init; }
    public bool IsAuthenticated { get; init; }

    public string? Name { get; init; }

    // first name and surname (the "name" claim), when the provider sends it
    public string? DisplayName { get; init; }
    public List<string> Roles { get; init; } = [];
}

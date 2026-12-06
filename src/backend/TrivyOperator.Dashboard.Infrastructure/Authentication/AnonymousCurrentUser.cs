using TrivyOperator.Dashboard.Application.Authentication.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// authentication off: nobody is signed in, and the authorization has to allow everything
public class AnonymousCurrentUser : ICurrentUser
{
    public bool IsAuthenticationEnabled => false;
    public bool IsAuthenticated => false;
    public string? Id => null;
    public string? Name => null;
    public string? DisplayName => null;
    public IReadOnlyList<string> Roles => [];
    public IReadOnlyList<string> Groups => [];
}

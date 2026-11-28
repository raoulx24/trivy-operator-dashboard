using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.SignalR;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// non-interactive requests (API calls, SignalR) get a 401 instead of a redirect to the identity provider: a redirect
// inside an XHR/fetch would end as an opaque cross-origin failure. Pages (the index.html fallback) are redirected.
// By endpoint (API controllers, hubs - so a new hub needs no change here), and by path for /api URLs that match no
// API endpoint (they fall to the index.html fallback)
public static class AuthenticationRequestClassifier
{
    public static bool IsNonInteractive(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            return true;
        }

        EndpointMetadataCollection? metadata = context.GetEndpoint()?.Metadata;

        return metadata?.GetMetadata<HubMetadata>() is not null ||
               metadata?.GetMetadata<IApiBehaviorMetadata>() is not null;
    }
}

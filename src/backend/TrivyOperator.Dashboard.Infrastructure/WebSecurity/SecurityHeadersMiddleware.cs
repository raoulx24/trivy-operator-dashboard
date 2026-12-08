namespace TrivyOperator.Dashboard.Infrastructure.WebSecurity;

// cheap, low-risk headers on every response (set at OnStarting, so error responses get them too; a header already set
// downstream is kept)
// - X-Content-Type-Options: nosniff - no MIME sniffing
// - X-Frame-Options: DENY + CSP frame-ancestors 'none' - no framing (clickjacking); the old header for old browsers
// - Referrer-Policy: no-referrer - the dashboard URLs (namespaces, images, CVEs) do not leak to the external links
// No full CSP: the Angular/PrimeNG inline styles make it a project of its own
public class SecurityHeadersMiddleware : IMiddleware
{
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        context.Response.OnStarting(() =>
            {
                IHeaderDictionary headers = context.Response.Headers;

                headers.TryAdd("X-Content-Type-Options", "nosniff");
                headers.TryAdd("X-Frame-Options", "DENY");
                headers.TryAdd("Content-Security-Policy", "frame-ancestors 'none'");
                headers.TryAdd("Referrer-Policy", "no-referrer");

                return Task.CompletedTask;
            }
        );

        return next(context);
    }
}

using Serilog;
using Serilog.Events;
using System.Text.RegularExpressions;
using TrivyOperator.Dashboard.Infrastructure.Authentication;
using TrivyOperator.Dashboard.Infrastructure.StaticFiles;
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Composition.Api;

public static partial class ApiPipelineExtensions
{
    public static void UseApiPipeline(
        this WebApplication app)
    {
        // first, so every response gets the headers (static files, errors, metrics)
        app.UseMiddleware<SecurityHeadersMiddleware>();

        app.UseForwardedHeaders();
        app.UsePublicPathBase();

        if (app.Environment.IsProduction())
        {
            app.UseExceptionHandler();
            app.UseHsts();
        }
        else
        {
            app.UseDeveloperExceptionPage();
        }

        // index.html is served only by the fallback endpoint (MapApiEndpoints), so it goes through authorization when
        // authentication is on; the static file middleware runs before routing and would skip it. The bundles stay
        // public (no data in them). No UseDefaultFiles: "/" reaches the fallback too. The precompressed copies (.br/.gz)
        // of the bundles are picked right before the static files (index.html stays uncompressed, from the fallback)
        StaticFileOptions staticFileOptions = CreateStaticFileOptions();
        app.UseWhen(
            context => !IsIndexHtml(context.Request.Path),
            branch =>
            {
                branch.UseMiddleware<PrecompressedStaticFilesMiddleware>();
                branch.UseStaticFiles(staticFileOptions);
            });

        app.MapStaticAssets();

        app.UseRouting();
        app.UseCors();
        // after CORS (preflights answered) and the forwarded headers (own origin = the public one)
        app.UseMiddleware<SameOriginRequestMiddleware>();

        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = (httpContext, _, _) =>
                httpContext.Request.Path.StartsWithSegments("/metrics")
                    ? LogEventLevel.Verbose
                    : LogEventLevel.Information;

            // the request line is written at the end of the request, when the user is known (authentication runs later
            // in the pipeline)
            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                string? user = AuthenticatedUserDescriber.Describe(httpContext.User);

                if (user is not null)
                {
                    diagnosticContext.Set("AuthenticatedUser", user);
                }
            };
        });
    }

    // under an ingress path (PublicBaseUrl with a path): the request path base, so the redirects built by the auth
    // handlers, the login/logout endpoints and swagger point inside the app. The ingress normally strips the path
    // (rewrite); if it does not, the path is split off here (like UsePathBase). Wins over X-Forwarded-Prefix
    private static void UsePublicPathBase(this WebApplication app)
    {
        PathString pathBase = app.Services.GetRequiredService<PublicAddress>().PathBase;

        if (!pathBase.HasValue)
        {
            return;
        }

        app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(pathBase, out PathString remaining))
            {
                context.Request.Path = remaining;
            }

            context.Request.PathBase = pathBase;

            return next(context);
        });
    }

    // shared with the index.html fallback, for its no-cache headers. Three kinds of files (see docs/work/static-files-caching.md):
    // - index.html: never stored;
    // - the build's hashed files (main-JNLBQNW6.js, chunk-*.js, styles-*.css, media/primeicons-*.woff2): the name changes with
    //   the content, so they are kept for good without asking;
    // - the rest, with names that stay when the content changes (assets/*, favicon.ico): kept, but checked on each use
    //   (no-cache): the browser sends back the ETag / Last-Modified the static file middleware gave it, and gets a 304 with no
    //   body while the file is unchanged.
    // The precompressed copies (main-X.js.br, picked by PrecompressedStaticFilesMiddleware) get the content type of the
    // original, their Content-Encoding, and the caching rule of the original name
    internal static StaticFileOptions CreateStaticFileOptions() =>
        new()
        {
            ContentTypeProvider = new PrecompressedContentTypeProvider(),
            OnPrepareResponse = ctx =>
            {
                IHeaderDictionary headers = ctx.Context.Response.Headers;
                string? path = ctx.File.PhysicalPath;

                if (PrecompressedContentTypeProvider.GetContentEncoding(ctx.File.Name) is { } contentEncoding)
                {
                    headers.ContentEncoding = contentEncoding;
                }

                if (path?.EndsWith("index.html") ?? false)
                {
                    headers.Append(
                        "Cache-Control",
                        "no-cache, no-store, must-revalidate");

                    headers.Append("Pragma", "no-cache");
                    headers.Append("Expires", "0");
                }
                else if (HashedFileNameRegex().IsMatch(PrecompressedContentTypeProvider.StripCompressionExtension(ctx.File.Name)))
                {
                    headers.Append(
                        "Cache-Control",
                        "public,max-age=2592000,immutable");
                }
                else
                {
                    headers.Append("Cache-Control", "no-cache");
                }
            },
        };

    // the names the Angular build gives its outputs: name-HASH.ext, the hash 8 upper case letters and digits
    [GeneratedRegex(@"-[A-Z0-9]{8}\.[a-z0-9]+$")]
    private static partial Regex HashedFileNameRegex();

    private static bool IsIndexHtml(PathString path) =>
        string.Equals(path.Value, "/index.html", StringComparison.OrdinalIgnoreCase);
}

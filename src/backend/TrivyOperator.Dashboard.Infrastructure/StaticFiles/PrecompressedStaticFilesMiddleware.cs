using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace TrivyOperator.Dashboard.Infrastructure.StaticFiles;

// serves the precompressed copies the Docker build writes next to the build outputs (x.js.br, x.js.gz; see
// docs/work/static-files-caching.md). Runs right before UseStaticFiles: when the browser accepts br (else gzip) and the
// copy exists in wwwroot, the request is pointed at it, and the static file middleware serves it (content type of the
// original by PrecompressedContentTypeProvider, Content-Encoding and caching by the static file options). Each copy is a
// file of its own, so it gets its own ETag. Vary: Accept-Encoding on every file that has a copy, whichever is sent, so a
// shared cache keeps them apart.
// Only GET/HEAD and the file types the Docker build compresses (no file system check for the API requests). With no
// copies in wwwroot (local runs) it never kicks in
public class PrecompressedStaticFilesMiddleware(IWebHostEnvironment environment) : IMiddleware
{
    private static readonly string[] CompressedExtensions = [".js", ".css", ".svg",];

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        PathString path = context.Request.Path;

        if (!(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) ||
            !path.HasValue ||
            !CompressedExtensions.Any(extension => path.Value.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            await next(context);

            return;
        }

        bool brExists = environment.WebRootFileProvider.GetFileInfo(path.Value + ".br").Exists;
        bool gzExists = environment.WebRootFileProvider.GetFileInfo(path.Value + ".gz").Exists;

        if (!brExists && !gzExists)
        {
            await next(context);

            return;
        }

        context.Response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);

        string? suffix = brExists && Accepts(context.Request, "br") ? ".br"
            : gzExists && Accepts(context.Request, "gzip") ? ".gz" : null;

        if (suffix is null)
        {
            await next(context);

            return;
        }

        context.Request.Path = path.Value + suffix;

        try
        {
            await next(context);
        }
        finally
        {
            context.Request.Path = path;
        }
    }

    // the encoding (or *) listed in Accept-Encoding, not with q=0
    private static bool Accepts(HttpRequest request, string encoding)
    {
        IList<StringWithQualityHeaderValue> acceptEncoding = request.GetTypedHeaders().AcceptEncoding;

        StringWithQualityHeaderValue? match =
            acceptEncoding.FirstOrDefault(value => StringSegment.Equals(
                    value.Value,
                    encoding,
                    StringComparison.OrdinalIgnoreCase
                )
            ) ??
            acceptEncoding.FirstOrDefault(value => value.Value == "*");

        return match is not null && match.Quality != 0;
    }
}

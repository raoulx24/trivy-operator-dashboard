using Microsoft.AspNetCore.StaticFiles;

namespace TrivyOperator.Dashboard.Infrastructure.StaticFiles;

// the content type of the precompressed copies the Docker build writes next to the build outputs (x.js.br, x.js.gz): the
// one of the original file (x.js), so the static file middleware serves them (it refuses unknown types) with the right
// type; the Content-Encoding is set by the static file options (see GetContentEncoding). Everything else as the default
// provider gives it
public class PrecompressedContentTypeProvider : IContentTypeProvider
{
    private readonly FileExtensionContentTypeProvider inner = new();

    public bool TryGetContentType(string subpath, out string contentType) =>
        inner.TryGetContentType(StripCompressionExtension(subpath), out contentType!);

    // "br" / "gzip" for a name ending in .br / .gz, null otherwise
    public static string? GetContentEncoding(string fileName)
    {
        if (fileName.EndsWith(".br", StringComparison.OrdinalIgnoreCase))
        {
            return "br";
        }

        return fileName.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? "gzip" : null;
    }

    // the name without .br / .gz (main-X.js.br -> main-X.js)
    public static string StripCompressionExtension(string fileName) =>
        GetContentEncoding(fileName) is null ? fileName : fileName[..^3];
}

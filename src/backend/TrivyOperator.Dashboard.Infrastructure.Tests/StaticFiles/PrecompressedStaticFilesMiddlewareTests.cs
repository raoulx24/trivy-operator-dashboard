using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using NSubstitute;
using TrivyOperator.Dashboard.Infrastructure.StaticFiles;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.StaticFiles;

// the folder has app.js with both copies, old.js with a gzip one, and plain.js without a copy
public sealed class PrecompressedStaticFilesMiddlewareTests : IDisposable
{
    private readonly PhysicalFileProvider files;
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("tod-tests-");
    private readonly PrecompressedStaticFilesMiddleware middleware;

    public PrecompressedStaticFilesMiddlewareTests()
    {
        DirectoryInfo root = folder.CreateSubdirectory("wwwroot");
        foreach (string name in (string[])["app.js", "app.js.br", "app.js.gz", "old.js", "old.js.gz", "plain.js",])
        {
            File.WriteAllText(Path.Combine(root.FullName, name), name);
        }

        File.WriteAllText(Path.Combine(folder.FullName, "outside.js.br"), "secret");
        files = new PhysicalFileProvider(root.FullName);
        IWebHostEnvironment environment = Substitute.For<IWebHostEnvironment>();
        environment.WebRootFileProvider.Returns(files);
        middleware = new PrecompressedStaticFilesMiddleware(environment);
    }

    public void Dispose()
    {
        files.Dispose();
        folder.Delete(true);
    }

    [Theory]
    [InlineData("gzip, deflate, br", "/app.js.br")]
    [InlineData("gzip", "/app.js.gz")]
    [InlineData("br;q=0, gzip", "/app.js.gz")]
    [InlineData("*", "/app.js.br")]
    [InlineData("deflate", "/app.js")]
    [InlineData(null, "/app.js")]
    public async Task Best_copy_that_the_browser_reads_is_served(string? accepted, string served)
    {
        Assert.Equal((served, "Accept-Encoding"), await Get("/app.js", accepted));
    }

    // a shared cache must not mix the copies, also when the plain file is sent
    [Theory]
    [InlineData("/old.js", "/old.js.gz", "Accept-Encoding")]
    [InlineData("/plain.js", "/plain.js", "")]
    [InlineData("/missing.js", "/missing.js", "")]
    [InlineData("/api/home", "/api/home", "")]
    public async Task File_without_a_copy_is_served_as_it_is(string path, string served, string vary)
    {
        Assert.Equal((served, vary), await Get(path, "br, gzip"));
    }

    [Fact]
    public async Task Only_reads_are_changed()
    {
        Assert.Equal("/app.js.br", (await Get("/app.js", "br", "HEAD")).Served);
        Assert.Equal("/app.js", (await Get("/app.js", "br", "POST")).Served);
    }

    [Theory]
    [InlineData("/../outside.js")]
    [InlineData("/x/../../outside.js")]
    public async Task File_outside_the_folder_is_not_found(string path)
    {
        Assert.Equal((path, string.Empty), await Get(path, "br"));
    }

    // the type is the one of the original file
    [Theory]
    [InlineData("app.js.br", "text/javascript", "br")]
    [InlineData("app.css.gz", "text/css", "gzip")]
    [InlineData("app.js", "text/javascript", null)]
    public void Copy_keeps_the_content_type(string name, string contentType, string? encoding)
    {
        Assert.True(new PrecompressedContentTypeProvider().TryGetContentType(name, out string type));

        Assert.Equal((contentType, encoding), (type, PrecompressedContentTypeProvider.GetContentEncoding(name)));
    }

    // the path that the static files get, and the Vary header
    private async Task<(string Served, string Vary)> Get(string path, string? accepted, string method = "GET")
    {
        DefaultHttpContext context = new() { Request = { Method = method, Path = path, }, };
        if (accepted is not null)
        {
            context.Request.Headers.AcceptEncoding = accepted;
        }

        string served = string.Empty;
        await middleware.InvokeAsync(
            context,
            x =>
            {
                served = x.Request.Path;

                return Task.CompletedTask;
            }
        );
        // the logs must show the address that was asked
        Assert.Equal(path, context.Request.Path);

        return (served, context.Response.Headers.Vary.ToString());
    }
}
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.FileRepository.Options;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Infrastructure.FileRepository.Factories;
using TrivyOperator.Dashboard.Infrastructure.FileRepository.Services;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.PersistenceAggregators;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ConfigAuditReports;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.FileRepository.Services;

// the reports are files in a folder of the test
public sealed class FileTrivyReportServiceTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("tod-tests-");
    private readonly DirectoryInfo reports;
    private readonly FileTrivyReportService<ConfigAuditReportCr, ConfigAuditReport, Uid> service;

    public FileTrivyReportServiceTests()
    {
        reports = folder.CreateSubdirectory("reports");
        IOptions<FileRepositoryOptions> options = Options.Create(
            new FileRepositoryOptions { BasePath = folder.FullName, ConfigAuditReportCrSubpath = "reports", }
        );
        ConfigAuditReportMapper mapper = new();
        service = new FileTrivyReportService<ConfigAuditReportCr, ConfigAuditReport, Uid>(
            new FolderNameFactory(options),
            options,
            new UidKeyedResourceAggregator<ConfigAuditReportCr, ConfigAuditReport>(mapper, mapper),
            NullLogger<FileTrivyReportService<ConfigAuditReportCr, ConfigAuditReport, Uid>>.Instance
        );
    }

    public void Dispose() => folder.Delete(true);

    [Fact]
    public async Task Files_are_read_with_one_or_more_reports()
    {
        Write("one.json", Report("one"));
        Write("more.json", $"\n [ {Report("two")}, {Report("three")} ]");
        Write("notes.txt", Report("four"));

        Assert.Equal("one three two", await Read());
    }

    // some editors write a mark at the start of the file
    [Fact]
    public async Task Byte_order_mark_is_accepted()
    {
        File.WriteAllText(Path.Combine(reports.FullName, "one.json"), Report("one"), new UTF8Encoding(true));

        Assert.Equal("one", await Read());
    }

    [Fact]
    public async Task Changed_and_removed_files_are_seen()
    {
        Write("a.json", Report("one"));
        Write("b.json", Report("two"));
        Assert.Equal("one two", await Read());

        Write("a.json", Report("three"));
        File.Delete(Path.Combine(reports.FullName, "b.json"));
        Assert.Equal("three", await Read());
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    [InlineData("{ \"metadata\": ")]
    [InlineData("\"text\"")]
    [InlineData("{ \"report\": { \"checks\": \"none\" } }")]
    public async Task Invalid_file_does_not_lose_the_others(string content)
    {
        Write("a.json", content);
        Write("b.json", Report("one"));

        Assert.Equal("one", await Read());
    }

    // more reports than the channel between the readers and the mapper holds
    [Fact]
    public async Task Large_file_is_read_to_the_end()
    {
        int count = (Environment.ProcessorCount * 4) + 50;
        Write("all.json", $"[ {string.Join(',', Enumerable.Range(1, count).Select(x => Report($"uid-{x}")))} ]");

        Assert.Equal(count, (await service.GetReportsAsync(TestContext.Current.CancellationToken)).Count);
    }

    [Fact]
    public async Task Missing_folder_has_no_reports()
    {
        reports.Delete(true);

        Assert.Equal(string.Empty, await Read());
    }

    private static string Report(string uid) =>
        $$"""{ "metadata": { "name": "{{uid}}", "uid": "{{uid}}", "namespace": "team-a" }, "report": {} }""";

    private void Write(string name, string content) =>
        File.WriteAllText(Path.Combine(reports.FullName, name), content);

    private async Task<string> Read()
    {
        IReadOnlyDictionary<Uid, ConfigAuditReport> found =
            await service.GetReportsAsync(TestContext.Current.CancellationToken);

        return string.Join(' ', found.Keys.Select(x => x.ToString()).Order());
    }
}
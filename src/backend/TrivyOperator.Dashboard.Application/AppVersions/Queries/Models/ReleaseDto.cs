using TrivyOperator.Dashboard.Domain.Releases.Entities;

namespace TrivyOperator.Dashboard.Application.AppVersions.Queries.Models;

public sealed record ReleaseDto(
    string TagName,
    string Name,
    string Body,
    string HtmlUrl,
    DateTime PublishedAt,
    DateTime CreatedAt,
    bool IsLatest
);

public static class GitHubReleaseExtensions
{
    public static ReleaseDto ToReleaseDto(this Release release) =>
        new(
            release.Version.Value,
            release.Name.Value,
            release.Description.Value,
            release.Url.InitialValue,
            release.PublishedAt.Value,
            release.CreatedAt.Value,
            release.IsLatest
        );
}

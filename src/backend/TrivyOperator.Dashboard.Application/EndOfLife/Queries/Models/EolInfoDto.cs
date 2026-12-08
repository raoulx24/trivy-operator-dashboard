using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;

namespace TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;

public sealed record EolInfoDto(
    EolSubjectKind Kind,
    string Name,
    string Version,
    EolStatus Status,
    EolNotApplicableReason? NotApplicableReason,
    string? ErrorMessage,
    string? Product,
    string? ProductLabel,
    string? ProductLink,
    string? ReleasePolicyLink,
    string? EolLabel,
    string? EoasLabel,
    string? EoesLabel,
    EolReleaseDto? Release,
    DateTime ResolvedAt
);

public sealed record EolReleaseDto(
    string Cycle,
    string? Codename,
    string Label,
    DateOnly? ReleaseDate,
    bool IsLts,
    DateOnly? LtsFrom,
    bool IsEol,
    DateOnly? EolFrom,
    bool IsMaintained,
    bool? IsEoas,
    DateOnly? EoasFrom,
    bool? IsEoes,
    DateOnly? EoesFrom,
    string? LatestVersion,
    DateOnly? LatestDate,
    string? LatestLink
);

public static class EolInfoDtoExtensions
{
    public static EolInfoDto ToEolInfoDto(this EolInfo info) =>
        new(
            info.Subject.Kind,
            info.Subject.Name,
            info.Subject.Version,
            info.Status,
            info.NotApplicableReason,
            info.ErrorMessage,
            info.Product?.Id.Value,
            info.Product?.Label,
            info.Product?.Link.InitialValue,
            info.Product?.ReleasePolicyLink.InitialValue,
            info.Product?.Labels.Eol,
            info.Product?.Labels.Eoas,
            info.Product?.Labels.Eoes,
            info.Release?.ToEolReleaseDto(),
            info.ResolvedAt.Value
        );

    public static EolReleaseDto ToEolReleaseDto(this EolRelease release) =>
        new(
            release.Cycle.Value,
            release.Codename,
            release.Label,
            release.ReleaseDate,
            release.IsLts,
            release.LtsFrom,
            release.IsEol,
            release.EolFrom,
            release.IsMaintained,
            release.IsEoas,
            release.EoasFrom,
            release.IsEoes,
            release.EoesFrom,
            release.Latest?.Name,
            release.Latest?.Date,
            release.Latest?.Link.InitialValue
        );
}

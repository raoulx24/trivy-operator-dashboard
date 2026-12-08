using TrivyOperator.Dashboard.Application.Trivy.Queries.Severities.Models;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Severities.Mappers;

public static class SeverityMappings
{
    public static SeverityDto ToDto(this Severity severity) => new(severity.Rank, severity.Value);
}

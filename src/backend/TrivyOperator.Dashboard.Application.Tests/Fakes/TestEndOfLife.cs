using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

internal static class TestEndOfLife
{
    // the support ends on the first day of the year
    public static EolInfoDto Info(string name, string version, string cycle, int endYear, bool isEol = false) => new(
        EolSubjectKind.Os,
        name,
        version,
        EolStatus.Ok,
        null,
        null,
        name,
        name,
        null,
        null,
        null,
        null,
        null,
        new EolReleaseDto(
            cycle,
            null,
            cycle,
            null,
            false,
            null,
            isEol,
            new DateOnly(endYear, 1, 1),
            !isEol,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        ),
        TestReports.Moment.Value
    );
}
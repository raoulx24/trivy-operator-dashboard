using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Tests.EndOfLife;

// supported release cycles, without any date
internal static class EolReleases
{
    public static EolRelease Release(string? cycle) => new(
        new EolCycle(cycle),
        null,
        cycle ?? string.Empty,
        null,
        false,
        null,
        false,
        null,
        true,
        null,
        null,
        null,
        null,
        null
    );
}
using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.EndOfLife.Services;

// the support phase of a resolved OS cycle on a day, as the base OS widget shows it (without its "risky" state)
// - the dates decide; a phase without a date falls back to the endoflife.date flag (as of the product fetch)
public static class EolLifecycle
{
    public static EolLifecycleState StateOf(EolInfo? info, DateOnly today)
    {
        if (info is not { Status: EolStatus.Ok, Release: { } release, })
        {
            return EolLifecycleState.Unknown;
        }

        bool isEol = release.EolFrom is { } eolFrom ? eolFrom <= today : release.IsEol;

        if (isEol)
        {
            return EolLifecycleState.Eol;
        }

        bool isEoas = release.EoasFrom is { } eoasFrom ? eoasFrom <= today : release.IsEoas == true;

        return isEoas ? EolLifecycleState.Eoas : EolLifecycleState.Supported;
    }
}

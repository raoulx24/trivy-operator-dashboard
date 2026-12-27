using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.Services;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Tests.EndOfLife.Services;

public sealed class EolLifecycleTests
{
    private static readonly DateOnly Today = new(2026, 1, 15);
    private static readonly EolSubject Subject = new(EolSubjectKind.Os, "debian", "12.5");

    // the flags are from the day the data was fetched, so they say the opposite of the dates here
    [Theory]
    [InlineData(-1, -1, EolLifecycleState.Eol)]
    [InlineData(0, -1, EolLifecycleState.Eol)]
    [InlineData(1, -1, EolLifecycleState.Eoas)]
    [InlineData(1, 0, EolLifecycleState.Eoas)]
    [InlineData(1, 1, EolLifecycleState.Supported)]
    public void Dates_decide_from_their_day_on(int eolInDays, int activeSupportInDays, EolLifecycleState expected)
    {
        EolRelease release = EolReleases.Release("12") with
        {
            EolFrom = Today.AddDays(eolInDays),
            IsEol = eolInDays > 0,
            EoasFrom = Today.AddDays(activeSupportInDays),
            IsEoas = activeSupportInDays > 0,
        };

        Assert.Equal(expected, StateOf(release));
    }

    [Theory]
    [InlineData(true, true, EolLifecycleState.Eol)]
    [InlineData(false, true, EolLifecycleState.Eoas)]
    [InlineData(false, false, EolLifecycleState.Supported)]
    // the product has no active support phase
    [InlineData(false, null, EolLifecycleState.Supported)]
    public void Without_dates_the_flags_decide(bool isEol, bool? isEoas, EolLifecycleState expected)
    {
        Assert.Equal(expected, StateOf(EolReleases.Release("12") with { IsEol = isEol, IsEoas = isEoas, }));
    }

    [Fact]
    public void Not_resolved_is_unknown()
    {
        Assert.Equal(EolLifecycleState.Unknown, EolLifecycle.StateOf(null, Today));
        Assert.Equal(EolLifecycleState.Unknown, EolLifecycle.StateOf(EolInfo.Pending(Subject), Today));
        Assert.Equal(EolLifecycleState.Unknown, EolLifecycle.StateOf(EolInfo.Failed(Subject, "made-up"), Today));
        Assert.Equal(
            EolLifecycleState.Unknown,
            EolLifecycle.StateOf(EolInfo.NotApplicable(Subject, EolNotApplicableReason.CycleNotFound), Today)
        );
    }

    private static EolLifecycleState StateOf(EolRelease release)
    {
        EolProduct product = new(
            new ProductId("debian"),
            "Debian",
            new ResourceUrl(null),
            new ResourceUrl(null),
            new EolPhaseLabels("made-up", null, null),
            [release,],
            null
        );

        return EolLifecycle.StateOf(EolInfo.Resolved(Subject, product, release), Today);
    }
}
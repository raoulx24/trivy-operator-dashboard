namespace TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;

// the support phase of an OS cycle on a day (see EolLifecycle)
public enum EolLifecycleState
{
    // the end of life has passed: no more fixes at all
    Eol,

    // the end of active support has passed: security fixes only, until the end of life
    Eoas,

    // neither has passed (or the cycle has no active support phase)
    Supported,

    // not resolved: no endoflife.date data for the OS (pending, not applicable, error)
    Unknown,
}

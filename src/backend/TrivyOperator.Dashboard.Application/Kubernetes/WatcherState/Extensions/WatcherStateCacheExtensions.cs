using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;

namespace TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Extensions;

public static class WatcherStateCacheExtensions
{
    // the reports of this type can be trusted to be complete: while a watcher is listing or recovering, some may be
    // missing, and what they use would look unused. For the clean-ups that delete what no report uses
    // false also when there is no watcher state of this type yet (nothing listed)
    public static bool AreAllGreen(this ICache<WatcherId, WatcherStateInfo> watcherStates, Type reportType)
    {
        WatcherStateInfo[] states =
        [
            .. watcherStates.Values.Where(x => x.Id.WatchedKubernetesObjectType == reportType),
        ];

        return states.Length > 0 && states.All(static x => x.Status == WatcherStateStatus.Green);
    }
}
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

internal static class WatcherStates
{
    public static void Set<TReport>(
        this TestCache<WatcherId, WatcherStateInfo> watchers,
        string namespaceName,
        WatcherStateStatus status
    )
    {
        WatcherId id = new(typeof(TReport), new WatcherScope(new ContextName(), new NamespaceName(namespaceName)));
        watchers[id] = new WatcherStateInfo(id, status, null, TestReports.Moment.Value, null);
    }
}
using k8s;
using System.Runtime.CompilerServices;
using TrivyOperator.Dashboard.Infrastructure.Shared.Utils;

namespace TrivyOperator.Dashboard.Infrastructure.Tests;

// the JSON options of the app (see KubernetesClientFactory); they cannot change after the first use, so they are set
// before any test runs
internal static class KubernetesJsonSetup
{
    [ModuleInitializer]
    internal static void Initialize() => KubernetesJson.AddJsonOptions(JsonUtils.ConfigureJsonSerializerOptions);
}
using System.Net;
using System.Text;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.ClientFactory.Abstractions;
using k8s;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ScanOnDemand.Kubernetes;

// the real Kubernetes client with a made-up API server: each call is recorded and answered by the test
internal sealed class FakeApiServer : DelegatingHandler
{
    public List<string> Calls { get; } = [];
    public string? LastBody { get; private set; }
    public Func<HttpRequestMessage, (HttpStatusCode Code, string Json)> Answer { get; set; } =
        _ => (HttpStatusCode.OK, "{}");

    public IKubernetesClientFactory ClientFactory
    {
        get
        {
            IKubernetesClientFactory factory = Substitute.For<IKubernetesClientFactory>();
            factory.GetClient(new ContextName("default-cluster"))
                .Returns(
                    new k8s.Kubernetes(new KubernetesClientConfiguration { Host = "http://cluster.example.com", }, this)
                );

            return factory;
        }
    }

    // the scans run only in the default cluster
    public static IContextProvider Contexts
    {
        get
        {
            IContextProvider contexts = Substitute.For<IContextProvider>();
            contexts.GetDefaultContext().Returns(new ContextName("default-cluster"));

            return contexts;
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ctx)
    {
        Calls.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ctx);
        (HttpStatusCode code, string json) = Answer(request);

        return new HttpResponseMessage(code)
        {
            RequestMessage = request,
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
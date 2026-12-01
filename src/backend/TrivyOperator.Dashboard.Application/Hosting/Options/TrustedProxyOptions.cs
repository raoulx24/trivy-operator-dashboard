namespace TrivyOperator.Dashboard.Application.Hosting.Options;

// the ForwardedHeaders section; read at startup for the composition: who may set X-Forwarded-For/-Proto/-Host
// (the ingress). Both empty: everybody (anyone reaching the pod directly can fake the client IP, scheme and host) -
// a warning is logged when authentication is on. An invalid entry stops the app at startup
// KnownNetworks - comma delimited CIDRs, e.g. the ingress controller pod CIDR "10.244.0.0/16"
// KnownProxies - comma delimited IPs
public class TrustedProxyOptions
{
    public string KnownNetworks { get; init; } = string.Empty;
    public string KnownProxies { get; init; } = string.Empty;
}

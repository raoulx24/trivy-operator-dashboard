namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Options;

// settings of the OSV.dev provider, section AdvisoryDetails:Osv - read only, no api key
// the service states no rate limit, so none is applied locally
public class OsvOptions
{
    public string BaseUrl { get; init; } = "https://api.osv.dev/v1/vulns";

    public int RequestTimeoutInSeconds { get; init; } = 30;
}

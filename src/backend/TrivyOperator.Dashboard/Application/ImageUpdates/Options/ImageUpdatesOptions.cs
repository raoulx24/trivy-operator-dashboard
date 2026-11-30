namespace TrivyOperator.Dashboard.Application.ImageUpdates.Options;

// section "ImageUpdates"; the registry lists are comma delimited, like ScanOnDemand's
public class ImageUpdatesOptions
{
    public bool Enabled { get; init; } = true;

    public int ProcessingIntervalInSeconds { get; init; } = 60;
    // check A (does the tag still point to the running digest)
    public int TagDigestTtlInMinutes { get; init; } = 360;
    // check B (newer tags of the same shape)
    public int TagListTtlInMinutes { get; init; } = 1440;
    public int ErrorTtlInMinutes { get; init; } = 30;
    // per request (each tag list page is a request)
    public int RequestTimeoutInSeconds { get; init; } = 30;

    public int MaxConcurrentRequests { get; init; } = 4;
    public int MaxConcurrentRequestsPerRegistry { get; init; } = 2;
    // safety cap on the tags read per repository (the page size depends on the registry: 1000 on Docker Hub, 100 on
    // Quay); a list cut there is marked truncated, so newer tags may be missing
    public int MaxTagsPerRepository { get; init; } = 10000;
    // registry requests started per tick (a tag list counts its pages, token requests are not counted); what is
    // left over stays due for the next tick; the calls in flight when the budget runs out may overshoot it a bit
    public int MaxRequestsPerTick { get; init; } = 200;

    // how long a subject no longer seen in the reports is kept, with its result and its cached registry data
    // (a report can be gone for a while during a rescan)
    public int SubjectGraceInMinutes { get; init; } = 120;

    // registry hosts, exact (myregistry.io) or with a leading wildcard (*.azurecr.io), applied to the SOURCE registry
    // (the one in the reports, before RegistryMappings); empty allow list: every registry is allowed;
    // the deny list wins over the allow list
    public string RegistryAllowList { get; init; } = string.Empty;
    public string RegistryDenyList { get; init; } = string.Empty;

    // optional folder (e.g. mounted docker config secrets); every file in it is read as a docker config json
    // (.dockerconfigjson) and the folder is watched for changes; empty: anonymous access only
    public string CredentialsFolder { get; init; } = string.Empty;

    // optional json file with an ImageUpdates:RegistryMappings section, added to configuration with reload on change
    public string? RegistryMappingsFile { get; init; }

    // source registry -> "host[/path prefix]" actually queried (e.g. docker.io -> harbor.local/dockerhub-proxy)
    public Dictionary<string, string> RegistryMappings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

using System.Text.Json.Serialization;

namespace TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ReportSchemas.Sboms;

public class LicenseContainerCr
{
    [JsonPropertyName("license")]
    public LicenseCr? License { get; set; }

    // CycloneDX: an entry has either "license" or "expression" (SPDX expression, e.g. "MIT OR Apache-2.0")
    [JsonPropertyName("expression")]
    public string? Expression { get; set; }
}

public class LicenseCr
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("url")]
    public string? Url { get; init; }
}

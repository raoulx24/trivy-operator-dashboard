using System.Text.Json.Serialization;

namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Models;

// the token endpoint response (Docker token auth spec); token and access_token are aliases
public sealed record RegistryTokenResponse(
    [property: JsonPropertyName("token")]
    string? Token,
    [property: JsonPropertyName("access_token")]
    string? AccessToken,
    [property: JsonPropertyName("expires_in")]
    int? ExpiresIn
);

public sealed record TagListResponse(
    [property: JsonPropertyName("name")]
    string? Name,
    [property: JsonPropertyName("tags")]
    List<string>? Tags
);

// an OCI image index / Docker manifest list; a single-platform manifest has no "manifests"
public sealed record ImageIndexResponse(
    [property: JsonPropertyName("mediaType")]
    string? MediaType,
    [property: JsonPropertyName("manifests")]
    List<ImageIndexEntry>? Manifests
);

public sealed record ImageIndexEntry(
    [property: JsonPropertyName("digest")]
    string? Digest,
    [property: JsonPropertyName("mediaType")]
    string? MediaType,
    [property: JsonPropertyName("platform")]
    ImageIndexPlatform? Platform,
    [property: JsonPropertyName("annotations")]
    Dictionary<string, string>? Annotations
);

public sealed record ImageIndexPlatform(
    [property: JsonPropertyName("os")]
    string? Os,
    [property: JsonPropertyName("architecture")]
    string? Architecture
);

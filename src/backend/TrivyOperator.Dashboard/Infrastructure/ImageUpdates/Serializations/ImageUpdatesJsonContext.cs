using System.Text.Json.Serialization;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Models;

namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Serializations;

[JsonSerializable(typeof(RegistryTokenResponse))]
[JsonSerializable(typeof(TagListResponse))]
[JsonSerializable(typeof(ImageIndexResponse))]
internal partial class ImageUpdatesJsonContext : JsonSerializerContext;

using System.Text.Json.Serialization;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Models;

namespace TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Serializations;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
)]
[JsonSerializable(typeof(DigestLifetimePersistenceModel))]
internal partial class DigestLifetimeJsonContext : JsonSerializerContext;

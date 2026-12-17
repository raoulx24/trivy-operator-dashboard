using System.Text.Json.Serialization;
using TrivyOperator.Dashboard.Infrastructure.Osv.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Osv.Serializations;

[JsonSerializable(typeof(OsvVulnerabilityResponse))]
internal partial class OsvJsonContext : JsonSerializerContext;

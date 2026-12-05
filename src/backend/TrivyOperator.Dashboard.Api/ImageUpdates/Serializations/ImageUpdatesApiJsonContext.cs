using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;

namespace TrivyOperator.Dashboard.Api.ImageUpdates.Serializations;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    GenerationMode = JsonSourceGenerationMode.Metadata
)]
[JsonSerializable(typeof(ProblemDetails))]
[JsonSerializable(typeof(ValidationProblemDetails))]

[JsonSerializable(typeof(IReadOnlyList<ImageUpdateInfoDto>))]
[JsonSerializable(typeof(ImageUpdateInfoDto))]
[JsonSerializable(typeof(ImageTagBuildsDto))]
[JsonSerializable(typeof(TagBuildDto))]
[JsonSerializable(typeof(IReadOnlyList<TagBuildDto>))]

public partial class ImageUpdatesApiJsonContext : JsonSerializerContext;

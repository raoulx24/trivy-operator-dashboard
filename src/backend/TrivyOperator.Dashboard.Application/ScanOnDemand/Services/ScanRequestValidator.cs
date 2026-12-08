using Microsoft.Extensions.Options;
using System.Collections.Frozen;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Abstractions;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ScanOnDemand.Services;

// the option lists are parsed once
// registry patterns: see RegistryPatternList; the deny list wins over the allow list
public sealed class ScanRequestValidator : IScanRequestValidator
{
    private readonly RegistryPatternList allowList;
    private readonly FrozenSet<ScanReportType> allowedReportTypes;
    private readonly RegistryPatternList denyList;

    public ScanRequestValidator(IOptions<ScanOnDemandOptions> options, ILogger<ScanRequestValidator> logger)
    {
        HashSet<ScanReportType> allowed = [];

        foreach (string value in Split(options.Value.AllowedReportTypes))
        {
            if (Enum.TryParse(value, true, out ScanReportType type) && Enum.IsDefined(type))
            {
                allowed.Add(type);
            }
            else
            {
                logger.LogWarning(
                    "ScanOnDemand:AllowedReportTypes contains an unknown report type: {reportType}",
                    value
                );
            }
        }

        allowedReportTypes = allowed.ToFrozenSet();
        allowList = RegistryPatternList.Parse(options.Value.RegistryAllowList);
        denyList = RegistryPatternList.Parse(options.Value.RegistryDenyList);
    }

    public IReadOnlySet<ScanReportType> AllowedReportTypes => allowedReportTypes;

    public ScanRequestValidation Validate(string? imageReference, IReadOnlyCollection<ScanReportType> requested)
    {
        List<string> errors = [];

        if (!ImageReference.TryParse(imageReference, out ImageReference? image, out string? parseError))
        {
            errors.Add(parseError);
        }
        else
        {
            string registry = image.Registry.Value;

            if (denyList.Matches(image.Registry))
            {
                errors.Add($"Registry '{registry}' is not allowed.");
            }
            else if (!allowList.IsEmpty && !allowList.Matches(image.Registry))
            {
                errors.Add($"Registry '{registry}' is not in the allowed registries.");
            }
        }

        FrozenSet<ScanReportType> reportTypes = requested.ToFrozenSet();

        if (allowedReportTypes.Count == 0)
        {
            errors.Add("No report type is allowed for scans on demand.");
        }
        else if (reportTypes.Count == 0)
        {
            errors.Add("Select at least one report type.");
        }
        else
        {
            ScanReportType[] notAllowed = [.. reportTypes.Where(x => !allowedReportTypes.Contains(x)),];

            if (notAllowed.Length > 0)
            {
                errors.Add($"Report types not allowed: {string.Join(", ", notAllowed)}.");
            }
        }

        return new ScanRequestValidation(image, reportTypes, errors);
    }

    private static string[] Split(string? value) => string.IsNullOrWhiteSpace(value) ? [] : value.Split(
        ',',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
    );
}

using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Services;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;

namespace TrivyOperator.Dashboard.Application.Tests.ScanOnDemand.Services;

public sealed class ScanRequestValidatorTests
{
    [Theory]
    // no lists: every registry
    [InlineData("", "", "nginx", true)]
    [InlineData("registry.example.com", "", "registry.example.com/app", true)]
    [InlineData("registry.example.com", "", "other.example.com/app", false)]
    // a short name is Docker Hub, not a way around the list
    [InlineData("registry.example.com", "", "nginx", false)]
    [InlineData("docker.io", "", "nginx", true)]
    [InlineData("", "docker.io", "nginx", false)]
    [InlineData("", "docker.io", "index.docker.io/library/nginx", false)]
    [InlineData("", "docker.io", "registry-1.docker.io/library/nginx", false)]
    // in both lists: denied
    [InlineData("*.example.com", "bad.example.com", "good.example.com/app", true)]
    [InlineData("*.example.com", "bad.example.com", "bad.example.com/app", false)]
    public void Registry_lists_are_applied(string allowed, string denied, string image, bool isValid)
    {
        ScanRequestValidator validator = Validator(
            new ScanOnDemandOptions
            {
                RegistryAllowList = allowed,
                RegistryDenyList = denied,
            }
        );

        Assert.Equal(isValid, validator.Validate(image, [ScanReportType.VulnerabilityReport,]).IsValid);
    }

    // the scans are turned off at the start of the app, with these reasons
    [Fact]
    public void With_an_invalid_registry_list_every_image_is_refused()
    {
        ScanRequestValidator validator = Validator(
            new ScanOnDemandOptions { RegistryAllowList = "docker.io/library", RegistryDenyList = "https://docker.io", }
        );

        Assert.Equal(2, validator.RegistryListErrors.Count);
        Assert.Contains("ScanOnDemand:RegistryAllowList", validator.RegistryListErrors[0]);
        Assert.Contains("ScanOnDemand:RegistryDenyList", validator.RegistryListErrors[1]);
        Assert.Equal(
            validator.RegistryListErrors,
            validator.Validate("registry.example.com/app", [ScanReportType.VulnerabilityReport,]).Errors
        );
        Assert.Empty(Validator(new ScanOnDemandOptions()).RegistryListErrors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not an image")]
    public void Invalid_image_is_refused(string? image)
    {
        ScanRequestValidation validation = Validator(new ScanOnDemandOptions())
            .Validate(image, [ScanReportType.VulnerabilityReport,]);

        Assert.False(validation.IsValid);
        Assert.Null(validation.Image);
        Assert.Single(validation.Errors);
    }

    [Fact]
    public void Report_types_outside_the_settings_are_refused()
    {
        ScanRequestValidator validator = Validator(
            new ScanOnDemandOptions { AllowedReportTypes = "vulnerabilityreport, SbomReport, ConfigAuditReport, 1", }
        );

        Assert.True(validator.Validate("nginx", [ScanReportType.SbomReport,]).IsValid);
        Assert.False(validator.Validate("nginx", [ScanReportType.SbomReport, (ScanReportType)99,]).IsValid);
        Assert.False(validator.Validate("nginx", []).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ConfigAuditReport")]
    public void Without_an_allowed_report_type_nothing_can_be_scanned(string allowedReportTypes)
    {
        ScanRequestValidator validator = Validator(
            new ScanOnDemandOptions { AllowedReportTypes = allowedReportTypes, }
        );

        Assert.Empty(validator.AllowedReportTypes);
        Assert.False(validator.Validate("nginx", [ScanReportType.VulnerabilityReport,]).IsValid);
    }

    // the user sees everything to correct at once
    [Fact]
    public void All_errors_are_returned() =>
        Assert.Equal(2, Validator(new ScanOnDemandOptions()).Validate("not an image", []).Errors.Count);

    private static ScanRequestValidator Validator(ScanOnDemandOptions options) => new(
        Microsoft.Extensions.Options.Options.Create(options),
        NullLogger<ScanRequestValidator>.Instance
    );
}
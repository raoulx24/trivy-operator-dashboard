using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Application.Trivy.SecurityAssessmentDetails.Providers;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.SecurityAssessmentDetails.Providers;

public sealed class HydratingSecurityAssessmentProviderTests
{
    // a check without data (its event is not handled yet) keeps its row
    [Fact]
    public async Task Report_gets_its_checks_back_in_their_order()
    {
        Check known = TestReports.Check("KSV001");
        ConfigAuditReport report = TestReports.Assessment<ConfigAuditReport>(
            "team-a",
            checks: [TestReports.Check("KSV002"), known, known,]
        );
        HydratingSecurityAssessmentProvider<ConfigAuditReport, ConfigAuditReportSlim> provider = new(
            new InMemoryResourceProvider<ConfigAuditReportSlim, Uid>(report.ToSlim()),
            new InMemoryDetailProvider<Check, CheckId>(known),
            NullLogger<HydratingSecurityAssessmentProvider<ConfigAuditReport, ConfigAuditReportSlim>>.Instance
        );

        ConfigAuditReport? result = await provider.GetResource(report.Id, TestContext.Current.CancellationToken);

        Assert.Equal(3, result!.Checks.Count);
        Assert.Equal(
            ("KSV002", "KSV002", Severities.Unknown),
            (result.Checks[0].CheckId.Value, result.Checks[0].Title.Value, result.Checks[0].Severity)
        );
        Assert.Equal([known, known,], result.Checks.Skip(1));
    }
}
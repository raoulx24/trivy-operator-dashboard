using TrivyOperator.Dashboard.Application.Shared.Queries.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class SpdxBomMappings
{
    // name: the document name when the report has no occurrence to take it from (e.g. a scan on demand result)
    public static SpdxBom ToSpdx(this SbomReport report, string? name = null)
    {
        ReportImageOccurrence occurrence = report.Occurrences.Newest() ?? new ReportImageOccurrence();

        return new SpdxBom
        {
            Name = name ?? occurrence.ImageMeta.Repo.Value,
            DocumentNamespace = $"http://spdx.org/spdxdocs/{Guid.NewGuid()}",
            CreationInfo = new SpdxCreationInfo
            {
                Created = report.SbomMetadata.GeneratedAt.Value,
                Creators =
                [
                    $"Tool: {report.Scanner.Name.Value} {report.Scanner.Version.Value}",
                    $"Organization: {report.Scanner.Vendor.Value}",
                ],
            },
            Packages =
            [
                .. report.Components.Select(component => new SpdxPackage
                    {
                        SPDXID = $"SPDXRef-{component.Id.Value}",
                        Name = component.Name.Value,
                        VersionInfo = component.Version.Value,
                        LicenseDeclared = component.Licenses.ToSpdxExpression() ?? "NOASSERTION",
                        LicenseConcluded = "NOASSERTION",
                    }
                ),
            ],
            HasExtractedLicensingInfos = [.. ToExtractedLicensingInfos(report.Components),],
            Relationships =
            [
                // what the document is about: the image
                .. report.Components.Where(component => component.Id == report.RootNodeBomRef)
                    .Take(1)
                    .Select(component => new SpdxRelationship
                        {
                            SpdxElementId = "SPDXRef-DOCUMENT",
                            RelatedSpdxElement = $"SPDXRef-{component.Id.Value}",
                            RelationshipType = "DESCRIBES",
                        }
                    ),
                .. report.Components.Where(component => !component.DependsOnIds.IsDefaultOrEmpty)
                    .SelectMany(component => component.DependsOnIds.Select(dependencyId => new SpdxRelationship
                            {
                                SpdxElementId = $"SPDXRef-{component.Id.Value}",
                                RelatedSpdxElement = $"SPDXRef-{dependencyId.Value}",
                                RelationshipType = "DEPENDS_ON",
                            }
                        )
                    ),
            ],
        };
    }

    // the text is mandatory, but the report has only the id
    private static IEnumerable<SpdxExtractedLicensingInfo> ToExtractedLicensingInfos(
        IEnumerable<Component> components
    ) =>
        components.SelectMany(static x => x.Licenses)
            .Select(static x => x.Id)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Select(static id => new SpdxExtractedLicensingInfo
                {
                    LicenseId = SpdxLicenseIds.ToExpressionTerm(id),
                    Name = id,
                    ExtractedText = $"Only the id is known: {id}",
                }
            )
            .Where(static x => SpdxLicenseIds.IsRef(x.LicenseId))
            .DistinctBy(static x => x.LicenseId);
}

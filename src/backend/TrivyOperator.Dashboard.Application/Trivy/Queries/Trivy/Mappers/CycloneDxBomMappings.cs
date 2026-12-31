using TrivyOperator.Dashboard.Application.Shared.Queries.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class CycloneDxBomMappings
{
    public static CycloneDxBom ToCycloneDx(this SbomReport report)
    {
        Component? rootComponent = report.Components.FirstOrDefault(component => component.Id == report.RootNodeBomRef);

        return new CycloneDxBom
        {
            BomFormat = report.SbomMetadata.BomFormat,
            SpecVersion = report.SbomMetadata.SpecVersion,
            SerialNumber = report.SbomMetadata.SerialNumber.Value,
            Version = report.SbomMetadata.Version,
            Metadata = new CycloneDxMetadata
            {
                Timestamp = report.SbomMetadata.GeneratedAt.Value,
                Tools =
                [
                    new CycloneDxTool
                    {
                        Vendor = report.Scanner.Vendor.Value,
                        Name = report.Scanner.Name.Value,
                        Version = report.Scanner.Version.Value,
                    },
                ],
                Component = rootComponent is null ? null : ToCycloneDxComponent(rootComponent, report.Layers, true),
            },
            Components =
            [
                .. report.Components.Where(component => component.Id != report.RootNodeBomRef)
                    .Select(component => ToCycloneDxComponent(component, report.Layers, false)),
            ],
            Dependencies =
            [
                .. report.Components.Where(component => !component.DependsOnIds.IsDefaultOrEmpty)
                    .Select(component => new CycloneDxDependency
                        {
                            Ref = component.Id.Value,
                            DependsOnXml =
                            [
                                .. component.DependsOnIds.Select(dependencyId => new CycloneDxDependency
                                    {
                                        Ref = dependencyId.Value,
                                    }
                                ),
                            ],
                        }
                    ),
            ],
        };
    }

    private static CycloneDxComponent ToCycloneDxComponent(
        Component component,
        IReadOnlyList<ImageLayer> layers,
        bool isRoot
    ) => new()
    {
        Name = component.Name.Value,
        Version = component.Version.Value,
        Type = component.Type.Value,
        BomRef = component.Id.Value,
        Purl = component.Purl is { IsValid: true, } purl ? purl.Value : null,
        Supplier = component.Supplier is null ? null : new CycloneDxSupplier
        {
            Name = component.Supplier.Name,
            Email = component.Supplier.Email,
            Phone = component.Supplier.Phone,
        },
        LicensesXml = ToCycloneDxLicenses(component.Licenses),
        Properties =
        [
            .. component.GetAllProperties(layers, isRoot)
                .Select(property => new CycloneDxProperty
                    {
                        Name = property.Name,
                        Value = property.Value,
                    }
                ),
        ],
    };

    // CycloneDX allows several licenses or one expression, not a mix: with any expression in the component, all of
    // them go into one expression (see ToSpdxExpression); null (omitted) when the component has no license
    // a license has an id or a name, not both; the id says more, but only one of the SPDX list is allowed: any other
    // (e.g. Artistic-dist) is written as the name
    private static CycloneDxLicenses? ToCycloneDxLicenses(IReadOnlyList<License> licenses)
    {
        if (licenses.Count == 0)
        {
            return null;
        }

        if (licenses.Any(static x => x.IsExpression))
        {
            return new CycloneDxLicenses
            {
                Expression = licenses.ToSpdxExpression(),
            };
        }

        return new CycloneDxLicenses
        {
            Licenses =
            [
                .. licenses.Select(static x => ToCycloneDxLicense(x)),
            ],
        };
    }

    private static CycloneDxLicense ToCycloneDxLicense(License license)
    {
        string? id = SpdxLicenseIds.Find(license.Id);

        return new CycloneDxLicense
        {
            Id = id,
            Name = id is null ? license.Name ?? license.Id : null,
            Url = license.Url?.ToString(),
        };
    }
}

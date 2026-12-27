using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Application.Trivy.SbomDetails.KubernetesEventProcessors;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.SbomDetails.KubernetesEventProcessors;

public sealed class PurlDetailsCollectorTests
{
    // a package on two paths of the image: its licenses are put together
    [Fact]
    public async Task Package_is_stored_once_with_all_its_licenses()
    {
        RecordedDetailStore<PurlDetail, Purl> purls = new();
        RecordedDetailStore<ImagePurls, Digest> images = new();
        PurlDetailsCollector<SbomReport> collector =
            new(purls, images, NullLogger<PurlDetailsCollector<SbomReport>>.Instance);

        await collector.ProcessEvent(
            TestEvents.Event<SbomReport, Digest>(
                TestReports.SbomReport(
                    components:
                    [
                        TestReports.Component("image"),
                        TestReports.Component("zlib", "pkg:deb/debian/zlib@1", [Named("Zlib"),]),
                        TestReports.Component("curl", "pkg:deb/debian/curl@8", [Named("MIT"),]),
                        TestReports.Component("curl-copy", "pkg:deb/debian/curl@8", [Named("MIT"), Named("BSD"),]),
                    ]
                )
            ),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(
            ["pkg:deb/debian/curl@8 BSD MIT", "pkg:deb/debian/zlib@1 Zlib",],
            purls.Stored.Select(x => $"{x.Id} {string.Join(' ', x.Licenses.Select(y => y.Id))}").Order()
        );
        ImagePurls image = Assert.Single(images.Stored);
        Assert.Equal(TestReports.ImageDigest, image.Id);
        Assert.Equal(["pkg:deb/debian/curl@8", "pkg:deb/debian/zlib@1",], image.Purls.Select(x => x.Value));
    }

    private static License Named(string id) => License.FromIdOrName(id, null, null)!;
}
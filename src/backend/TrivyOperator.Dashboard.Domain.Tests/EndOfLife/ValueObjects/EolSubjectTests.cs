using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Domain.Tests.EndOfLife.ValueObjects;

public sealed class EolSubjectTests
{
    [Fact]
    public void Same_os_is_the_same_subject()
    {
        EolSubject subject = EolSubject.FromOs(new Os(new OsFamily(" Alpine "), new OsName(" 3.18.4 "), null));

        Assert.True(subject.IsValid);
        Assert.Equal(new EolSubject(EolSubjectKind.Os, "alpine", "3.18.4"), subject);
        Assert.Equal("Os:alpine:3.18.4", subject.ToString());
    }

    // e.g. an image without an operating system
    [Theory]
    [InlineData(null, "12")]
    [InlineData("debian", null)]
    [InlineData(" ", " ")]
    public void Without_a_family_or_a_version_it_is_not_valid(string? family, string? name)
    {
        Assert.False(EolSubject.FromOs(new Os(new OsFamily(family), new OsName(name), null)).IsValid);
        Assert.False(new EolSubject(EolSubjectKind.Os, family, name).IsValid);
    }
}
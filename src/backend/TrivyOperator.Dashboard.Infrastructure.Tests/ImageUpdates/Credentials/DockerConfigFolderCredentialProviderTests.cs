using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using System.Text;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Credentials;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ImageUpdates.Credentials;

// each test has its own temporary folder; an entry is recognised by its user name
public sealed class DockerConfigFolderCredentialProviderTests : IDisposable
{
    private readonly FakeTimeProvider clock = new();
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("tod-tests-");
    private readonly DockerConfigFolderCredentialProvider provider;

    public DockerConfigFolderCredentialProviderTests() => provider = Provider(folder.FullName);

    public void Dispose()
    {
        if (Directory.Exists(folder.FullName))
        {
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData("registry.example.com", "registry.example.com")]
    [InlineData("https://Registry.example.com/v2/", "registry.example.com")]
    [InlineData("registry.example.com:5000", "registry.example.com:5000")]
    [InlineData("*.example.com", "registry.example.com")]
    [InlineData("registry.example.com/team", "registry.example.com")]
    [InlineData("registry.example.com/team/app", "registry.example.com")]
    // the ways to write Docker Hub
    [InlineData("https://index.docker.io/v1/", "docker.io")]
    [InlineData("registry-1.docker.io", "docker.io")]
    [InlineData("registry.hub.docker.com", "docker.io")]
    public void Credential_is_found(string key, string registry)
    {
        Write("a.json", Entry(key, "user"));

        Assert.Equal("user", Find(registry));
    }

    // a password sent to the wrong host is a leaked password
    [Theory]
    [InlineData("registry.example.com", "other.example.com")]
    [InlineData("registry.example.com", "registry.example.com.evil.io")]
    [InlineData("registry.example.com", "evil-registry.example.com")]
    [InlineData("registry.example.com", "registry.example.com:5000")]
    [InlineData("registry.example.com:5000", "registry.example.com")]
    [InlineData("*.example.com", "example.com")]
    [InlineData("*.example.com", "a.b.example.com")]
    [InlineData("*.example.com", "evil-example.com")]
    // the dot is a dot
    [InlineData("registry.example.com", "registryxexample.com")]
    [InlineData("registry.example.com/other", "registry.example.com")]
    // whole path segments: "te" is not "team"
    [InlineData("registry.example.com/te", "registry.example.com")]
    public void Credential_of_another_registry_is_not_used(string key, string registry)
    {
        Write("a.json", Entry(key, "user"));

        Assert.Null(Find(registry));
    }

    [Theory]
    [InlineData("registry.example.com/team", "registry.example.com")]
    [InlineData("registry.example.com/team/app", "registry.example.com/team")]
    [InlineData("registry.example.com", "*.example.com")]
    [InlineData("*.example.com/team", "registry.example.com")]
    public void Most_specific_entry_wins(string specific, string general)
    {
        Write("a.json", Entry(specific, "specific"));
        Write("b.json", Entry(general, "general"));

        Assert.Equal("specific", Find("registry.example.com"));
    }

    [Fact]
    public void Later_file_wins_between_equal_entries()
    {
        Write("b.json", Entry("registry.example.com", "later"));
        Write("a.json", Entry("registry.example.com", "earlier"));

        Assert.Equal("later", Find("registry.example.com"));
    }

    [Fact]
    public void All_forms_of_an_entry_are_read()
    {
        string auth = Convert.ToBase64String(Encoding.UTF8.GetBytes("user:pass:word"));
        Write(
            ".dockerconfigjson",
            $$"""
            { "auths": {
              "auth.example.com": { "auth": "{{auth}}" },
              "plain.example.com": { "username": "user", "password": "secret" },
              "identity.example.com": { "identitytoken": "identity" },
              "token.example.com": { "registrytoken": "token" }
            } }
            """
        );
        // the old form has the entries at the root
        Write("dockercfg", """{ "old.example.com": { "username": "old", "password": "secret" } }""");

        // the password can have a ':'
        Assert.Equal(("user", "pass:word"), UserPassword("auth.example.com"));
        Assert.Equal(("user", "secret"), UserPassword("plain.example.com"));
        Assert.Equal("identity", provider.Find("identity.example.com", "app")?.IdentityToken);
        Assert.Equal("token", provider.Find("token.example.com", "app")?.RegistryToken);
        Assert.Equal(("old", "secret"), UserPassword("old.example.com"));
    }

    [Fact]
    public void Unusable_entry_does_not_lose_the_others()
    {
        Write(
            "a.json",
            """
            { "auths": {
              "one.example.com": { "auth": "not base64!" },
              "two.example.com": {},
              "three.example.com": "text",
              "not a host": { "username": "user", "password": "secret" },
              "registry.example.com": { "username": "user", "password": "secret" }
            } }
            """
        );

        Assert.Null(Find("one.example.com"));
        Assert.Null(Find("two.example.com"));
        Assert.Null(Find("three.example.com"));
        Assert.Equal("user", Find("registry.example.com"));
    }

    [Fact]
    public void Changed_and_removed_files_are_noticed_after_a_minute()
    {
        Write("a.json", Entry("registry.example.com", "old"));
        Write("b.json", Entry("other.example.com", "other"));
        Assert.Equal(("old", "other"), (Find("registry.example.com"), Find("other.example.com")));

        Write("a.json", Entry("registry.example.com", "new"));
        File.Delete(PathOf("b.json"));
        clock.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(("old", "other"), (Find("registry.example.com"), Find("other.example.com")));

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(("new", null), (Find("registry.example.com"), Find("other.example.com")));
    }

    [Theory]
    [InlineData("{ \"auths\": ")]
    [InlineData("[]")]
    [InlineData("")]
    public void Broken_file_keeps_its_previous_entries_until_it_is_repaired(string broken)
    {
        Write("a.json", Entry("registry.example.com", "old"));
        Write("b.json", Entry("other.example.com", "other"));
        Assert.Equal("old", Find("registry.example.com"));

        Write("a.json", broken);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(("old", "other"), (Find("registry.example.com"), Find("other.example.com")));

        Write("a.json", Entry("registry.example.com", "new"));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal("new", Find("registry.example.com"));
    }

    [Fact]
    public void Missing_folder_keeps_the_previous_entries()
    {
        Write("a.json", Entry("registry.example.com", "user"));
        Assert.Equal("user", Find("registry.example.com"));

        folder.Delete(true);
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal("user", Find("registry.example.com"));
    }

    // Kubernetes keeps the older versions of a mounted secret in such entries
    [Fact]
    public void Entries_that_start_with_two_dots_are_skipped()
    {
        Write("..old.json", Entry("registry.example.com", "old"));

        Assert.Null(Find("registry.example.com"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("does-not-exist")]
    public void Without_a_folder_everything_is_anonymous(string name) =>
        Assert.Null(Provider(name).Find("registry.example.com", "team/app"));

    [Fact]
    public void Text_of_a_credential_has_no_secret()
    {
        Write("a.json", Entry("registry.example.com", "user"));

        Assert.Equal("a.json:registry.example.com", $"{provider.Find("registry.example.com", "team/app")}");
    }

    private DockerConfigFolderCredentialProvider Provider(string path)
    {
        IOptionsMonitor<ImageUpdatesOptions> options = Substitute.For<IOptionsMonitor<ImageUpdatesOptions>>();
        options.CurrentValue.Returns(new ImageUpdatesOptions { CredentialsFolder = path, });

        return new DockerConfigFolderCredentialProvider(
            options,
            clock,
            NullLogger<DockerConfigFolderCredentialProvider>.Instance
        );
    }

    private string? Find(string registry) => provider.Find(registry, "team/app")?.Username;

    private (string?, string?) UserPassword(string registry)
    {
        RegistryCredential? credential = provider.Find(registry, "team/app");

        return (credential?.Username, credential?.Password);
    }

    private string PathOf(string name) => Path.Combine(folder.FullName, name);

    private void Write(string name, string content) => File.WriteAllText(PathOf(name), content);

    private static string Entry(string key, string user) =>
        $$"""{ "auths": { "{{key}}": { "username": "{{user}}", "password": "secret" } } }""";
}
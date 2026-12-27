using Microsoft.Extensions.Configuration;

namespace TrivyOperator.Dashboard.Composition.Tests.Fakes;

// the settings file that is shipped, with the changes of a test; the settings of the developer are not read
internal static class TestSettings
{
    // changes: "name=value", separated by ";"
    public static IConfiguration With(string changes = "") => new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
        .AddInMemoryCollection(
            changes.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => x.Split('=', 2))
                .Select(x => KeyValuePair.Create<string, string?>(x[0], x[1]))
        )
        .Build();
}
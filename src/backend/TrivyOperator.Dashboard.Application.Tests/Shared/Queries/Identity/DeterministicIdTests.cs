using TrivyOperator.Dashboard.Application.Shared.Queries.Identity;

namespace TrivyOperator.Dashboard.Application.Tests.Shared.Queries.Identity;

public sealed class DeterministicIdTests
{
    // calculated outside the app (SHA-256 of the values, each one ended by 0x1F): the frontend keeps these ids
    [Fact]
    public void Id_of_the_same_values_never_changes() => Assert.Equal(
        new Guid("c1755044-0690-0b62-38a5-c3c6f3fea3db"),
        DeterministicId.Create("sha256:abc", "team-a")
    );

    [Fact]
    public void Other_values_have_another_id()
    {
        Guid id = DeterministicId.Create("ab", "c");

        Assert.NotEqual(id, DeterministicId.Create("a", "bc"));
        Assert.NotEqual(id, DeterministicId.Create("c", "ab"));
        Assert.NotEqual(id, DeterministicId.Create("ab"));
    }

    [Fact]
    public void Number_is_the_same_as_its_text() =>
        Assert.Equal(DeterministicId.Create("1", "a"), DeterministicId.Create(1, "a"));

    [Fact]
    public void Order_inside_a_list_does_not_matter() => Assert.Equal(
        DeterministicId.Create("x", new[] { "a", "b", }),
        DeterministicId.Create("x", new[] { "b", "a", })
    );

    [Fact]
    public void Rows_of_a_table_are_kept_apart() => Assert.NotEqual(
        DeterministicId.Create((object)new[] { new[] { "a", "b", }, new[] { "c", }, }),
        DeterministicId.Create((object)new[] { new[] { "a", }, new[] { "b", "c", }, })
    );
}
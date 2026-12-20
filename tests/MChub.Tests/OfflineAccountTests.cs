using MChub.Core.Accounts;

namespace MChub.Tests;

public sealed class OfflineAccountTests
{
    [Fact]
    public void OfflineUuid_IsDashedAndDeterministic()
    {
        var first = OfflineAccount.OfflineUuid("Steve");
        var second = OfflineAccount.OfflineUuid("Steve");

        Assert.Equal(first, second);
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", first);
    }

    [Fact]
    public void Create_UsesGivenNameAndLegacyUserType()
    {
        var session = OfflineAccount.Create("  Alex  ");

        Assert.Equal("Alex", session.Username);
        Assert.Equal("legacy", session.UserType);
        Assert.Equal(32, session.AccessToken.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345678901234567")]
    [InlineData("bad name")]
    [InlineData("bad-name")]
    public void NormalizeUsername_RejectsInvalidInput(string name)
    {
        Assert.Throws<ArgumentException>(() => OfflineAccount.NormalizeUsername(name));
    }
}

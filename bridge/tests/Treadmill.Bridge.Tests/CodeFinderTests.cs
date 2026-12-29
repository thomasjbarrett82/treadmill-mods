using IFit;
using IFit.Client;
using IFit.Tests;
using Xunit;

namespace Treadmill.Bridge.Tests;

public class CodeFinderTests
{
    readonly FakeTreadmill fake = new();
    readonly List<string> said = [];
    int made;

    Task<string> Find(string first, params string[] known) =>
        CodeFinder.FindAsync(() => { made++; return new IFitBleClient(fake, null, FakeTreadmill.FastOptions); }, first, said.Add, default, 0, known);

    [Fact]
    public async Task Finds_the_code_and_changes_nothing_else()
    {
        var before = fake.Values.ToDictionary(v => v.Key, v => Convert.ToHexString(v.Value));
        Assert.Equal(FakeTreadmill.ValidCode, await Find("", "00ff", "01", FakeTreadmill.ValidCode, "02"));
        Assert.Equal(["Connecting to the treadmill", "Trying activation code 1 of 4", "Trying activation code 2 of 4", "Trying activation code 3 of 4"], said);
        Assert.Equal(before.OrderBy(v => v.Key), fake.Values.ToDictionary(v => v.Key, v => Convert.ToHexString(v.Value)).OrderBy(v => v.Key));
        Assert.False(fake.IsConnected);
    }

    [Fact]
    public async Task Tries_the_saved_code_first()
    {
        Assert.Equal(FakeTreadmill.ValidCode, await Find(FakeTreadmill.ValidCode, "00ff", "01"));
        Assert.Equal("Trying activation code 1 of 3", said[^1]);
    }

    [Fact]
    public async Task Says_when_no_code_works()
    {
        var error = await Assert.ThrowsAsync<IFitException>(() => Find("", "00ff", "01"));
        Assert.StartsWith("none of the 2 known", error.Message);
        Assert.False(fake.IsConnected);
    }

    [Fact]
    public async Task Does_nothing_while_the_belt_runs()
    {
        fake.Set("Mode", 2);
        await Assert.ThrowsAsync<ConfigException>(() => Find("", FakeTreadmill.ValidCode));
        Assert.False(fake.Enabled);
        Assert.Equal(1, made);
    }

    [Fact]
    public async Task Gives_up_on_a_treadmill_that_does_not_answer()
    {
        fake.IgnoreRequests = true;
        await Assert.ThrowsAsync<IFitException>(() => Find("", FakeTreadmill.ValidCode));
        Assert.Equal(3, made);
    }
}

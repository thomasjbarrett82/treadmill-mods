using IFit;
using Xunit;

namespace Treadmill.Bridge.Tests;

public class ScanTests
{
    readonly StringWriter output = new() { NewLine = "\n" }, errors = new() { NewLine = "\n" };

    static IFitDevice Device(string? name) => new("AA:BB:CC:DD:EE:FF", name, 1, [], "1a2b");

    Task<int> Run(params IFitDevice[] devices) => Scan.RunAsync(() => Task.FromResult<IReadOnlyList<IFitDevice>>(devices), output, errors);

    [Fact]
    public async Task Shows_one_line_for_each_treadmill()
    {
        Assert.Equal(0, await Run(Device("I_TL"), Device(null)));
        Assert.Equal("AA:BB:CC:DD:EE:FF\t1a2b\tI_TL\nAA:BB:CC:DD:EE:FF\t1a2b\t\n", output.ToString());
        Assert.Equal("", errors.ToString());
    }

    [Fact]
    public void A_name_cannot_look_like_another_line() =>
        Assert.Equal("AA:BB:CC:DD:EE:FF\t1a2b\tx  11:22:33:44:55:66 0000", Scan.Line(Device("x\r\n11:22:33:44:55:66\t0000")));

    [Fact]
    public async Task Says_when_there_is_none()
    {
        Assert.Equal(1, await Run());
        Assert.StartsWith("Error: no iFit treadmill found", errors.ToString());
    }

    [Fact]
    public async Task Says_when_Bluetooth_does_not_work()
    {
        Assert.Equal(1, await Scan.RunAsync(() => throw new InvalidOperationException("off"), output, errors));
        Assert.StartsWith("Error: could not scan", errors.ToString());
    }
}

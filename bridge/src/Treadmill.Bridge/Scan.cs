using IFit;

namespace Treadmill.Bridge;

/// Shows which iFit treadmills are near. It only listens: it does not connect to any.
static class Scan
{
    public static async Task<int> RunAsync(Func<Task<IReadOnlyList<IFitDevice>>> find, TextWriter output, TextWriter errors)
    {
        IReadOnlyList<IFitDevice> devices;
        try { devices = await find(); }
        catch (Exception e)
        {
            errors.WriteLine($"Error: could not scan. Is Bluetooth turned on? {e.Message}");
            return 1;
        }
        foreach (var device in devices) output.WriteLine(Line(device));
        if (devices.Count > 0) return 0;
        errors.WriteLine("Error: no iFit treadmill found. Turn it on, close the iFit app, and try again");
        return 1;
    }

    /// Address, code on the treadmill's screen, and name, with tabs between them: release/install.ps1 reads this.
    /// The name comes from whoever is transmitting, so nothing in it may look like another line or column.
    public static string Line(IFitDevice device) =>
        $"{device.Address}\t{device.Code}\t{string.Concat((device.Name ?? "").Select(c => char.IsControl(c) ? ' ' : c)).Trim()}";
}

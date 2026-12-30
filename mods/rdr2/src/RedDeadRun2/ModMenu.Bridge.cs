using System;
using System.IO;
using System.Linq;
using RedDeadRun2.Core;
using Treadmill.Shared;
using MenuItem = RedDeadRun2.Core.MenuItem;

namespace RedDeadRun2;

/// The Bridge menu. Its settings are kept in the bridge's own config file, except those for starting it.
public sealed partial class ModMenu
{
    readonly BridgeConfig config;
    readonly BridgeHost host;
    readonly Func<string> bridgeStatus;
    readonly MenuPage bridgeMenu = new("Bridge");
    bool bridgeChanged; // restart it when the user leaves the menu

    void FillBridge()
    {
        var menu = bridgeMenu;
        // The full text goes below, as there is little room beside the title.
        menu.Items.Add(new MenuItem("Status") { Value = () => Short(bridgeStatus()), Description = () => bridgeStatus() + ". The bridge reads the treadmill over Bluetooth. Close the iFit app first, as only one can connect." });
        Button(menu, "Start or restart the bridge", "Changes made here also restart it when you leave this menu.", () => { bridgeChanged = false; host.Restart(); });
        Button(menu, "Stop the bridge", "Your character stops, but NOT THE BELT.", () => { bridgeChanged = false; host.Stop(); });
        Option(menu, "Start automatically", "With the game, and when you follow the treadmill.", () => settings.BridgeAutoStart, v => settings.BridgeAutoStart = v);
        Option(menu, "Simulated treadmill", "Pretend speeds, to try the mod without a treadmill.", () => settings.BridgeSimulate, v => { settings.BridgeSimulate = v; bridgeChanged = true; });

        Text(menu, "Treadmill address", "Such as AA:BB:CC:DD:EE:FF. The bridge's \"ifit scan\" command finds it.", () => config.Address,
            t => BridgeConfig.IsAddress(t) && Change(() => config.Address = t.ToUpperInvariant()));
        BridgeNumber("Speed smoothing (seconds)", "Higher is steadier, lower reacts faster.", () => config.Smoothing, v => config.Smoothing = v, 0, 0.5, 1, 1.5, 2, 3);
        BridgeNumber("Signal lost after (seconds)", "Your character stops when there has been no reading for this long.", () => config.SignalLostAfter, v => config.SignalLostAfter = v, 1, 1.5, 2, 3, 4, 5);
        BridgeNumber("Reading time limit (seconds)", "A reading that takes longer has failed.", () => config.ReadTimeout, v => config.ReadTimeout = v, 1, 2, 3, 4, 5);

        // Not one of the mod's own keys, or using that would stop the bridge.
        menu.Items.Add(new MenuItem("Key to stop the bridge", "Works in any window. The mod's own stop key is under Options, Keys.")
        {
            Value = () => $"< {config.StopKey} >",
            Changed = by =>
            {
                string[] taken = { settings.MenuKey.ToString(), settings.ToggleKey.ToString(), settings.AutopilotKey.ToString() };
                string now = config.StopKey;
                var free = BridgeConfig.StopKeys.Where(k => k == now || !taken.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
                Change(() => config.StopKey = free[(free.IndexOf(now) + by + free.Count) % free.Count]);
            },
        });

        menu.Items.Add(MenuItem.Switch("Allow incline control", "Lets the game MOVE THE REAL TREADMILL, within the limits below. Must also be turned on in the Incline menu.", () => config.InclineEnabled, on =>
        {
            if (on && !config.HasActivationCode) screen.Notice("Find or enter the activation code first.");
            else Change(() => config.InclineEnabled = on);
        }));
        Button(menu, "Find the activation code", "Stop the belt first. Tries the known codes on your treadmill, which can take a few minutes, saves the one that works and ALLOWS INCLINE CONTROL.", () =>
        {
            bridgeChanged = false; // it is started afresh anyway
            host.FindCode();
        });
        Text(menu, "Activation code", "Needed for incline control only. Or let \"Find the activation code\" fill it in. Keep it secret.", () => config.HasActivationCode ? "Set" : "Not set",
            t => BridgeConfig.IsCode(t) && Change(() => config.SetActivationCode(t)), secret: true);

        BridgeNumber("Incline: never below (%)", "The bridge's limit for every game. The Incline menu has the mod's own.", () => config.InclineMin, v => config.SetIncline(min: v), 0, 0.5, 1, 1.5, 2, 3);
        BridgeNumber("Incline: never above (%)", "The bridge's limit for every game. Try a low one first.", () => config.InclineMax, v => config.SetIncline(max: v), 1, 2, 3, 4, 5, 6, 8, 10, 12, 15);
        BridgeNumber("Incline: put back to (%)", "When you stop, or the game closes.", () => config.InclineReset, v => config.SetIncline(reset: v), 0, 0.5, 1, 1.5, 2, 3);

        Option(menu, "Log treadmill changes", "Records speed and mode changes in the logs folder beside the bridge's config.", () => settings.BridgeLog, v => { settings.BridgeLog = v; bridgeChanged = true; });
        Text(menu, "Port", "Restart the game afterwards to apply it.", () => settings.BridgePort.ToString(),
            t => int.TryParse(t, out int port) && port is >= 1 and <= 65535 && Set(() => settings.BridgePort = port));
    }

    void BridgeNumber(string title, string description, Func<double> get, Action<double> set, params double[] choices) =>
        bridgeMenu.Items.Add(MenuItem.Choice(title, description, get, v => Change(() => set(v)), Show, choices));

    /// Returns false if the file could not be written.
    bool Change(Action write)
    {
        try { write(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            screen.Notice("Could not save the bridge's settings: " + e.Message);
            return false;
        }
        bridgeChanged = true;
        return true;
    }

    /// Call on every tick.
    void UpdateBridge()
    {
        if (!bridgeChanged || stack.Current == bridgeMenu) return;
        bridgeChanged = false;
        if (settings.BridgeAutoStart || host.Running) host.Restart();
    }
}

using System;
using System.IO;
using System.Linq;
using GTA.UI;
using GTRunV.Core;
using LemonUI.Menus;
using Treadmill.Shared;

namespace GTRunV;

/// The Bridge menu. Its settings are kept in the bridge's own config file, except those for starting it.
public sealed partial class ModMenu
{
    readonly BridgeConfig config;
    readonly BridgeHost host;
    readonly Func<string> bridgeStatus;
    readonly NativeMenu bridgeMenu = Menu("Bridge", "Connection to the treadmill");
    readonly NativeItem statusItem = new("Status", "The bridge reads the treadmill over Bluetooth. Close the iFit app first, as only one can connect.");
    bool bridgeChanged; // restart it when the user leaves the menu
    bool refreshing;
    Action showIncline = () => { }; // shows what is in the file again
    Action showStopKeys = () => { }; // offers those that the mod does not use
    int searchesSeen;

    void FillBridge()
    {
        var menu = bridgeMenu;
        menu.Add(statusItem);
        Button(menu, "Start or restart the bridge", "Changes made here also restart it when you leave this menu.", () => { bridgeChanged = false; host.Restart(); });
        Button(menu, "Stop the bridge", "Your character stops, but NOT THE BELT.", () => { bridgeChanged = false; host.Stop(); });
        Option(menu, "Start automatically", "With the game, and when you follow the treadmill.", settings.BridgeAutoStart, v => settings.BridgeAutoStart = v);
        Option(menu, "Simulated treadmill", "Pretend speeds, to try the mod without a treadmill.", settings.BridgeSimulate, v => { settings.BridgeSimulate = v; bridgeChanged = true; });

        Text(menu, "Treadmill address", "Such as AA:BB:CC:DD:EE:FF. The bridge's \"ifit scan\" command finds it.", () => config.Address,
            t => BridgeConfig.IsAddress(t) && Change(() => config.Address = t.ToUpperInvariant()));
        BridgeNumber("Speed smoothing (seconds)", "Higher is steadier, lower reacts faster.", () => config.Smoothing, v => config.Smoothing = v, 0, 0.5, 1, 1.5, 2, 3);
        BridgeNumber("Signal lost after (seconds)", "Your character stops when there has been no reading for this long.", () => config.SignalLostAfter, v => config.SignalLostAfter = v, 1, 1.5, 2, 3, 4, 5);
        BridgeNumber("Reading time limit (seconds)", "A reading that takes longer has failed.", () => config.ReadTimeout, v => config.ReadTimeout = v, 1, 2, 3, 4, 5);

        // Not one of the mod's own keys, or using that would stop the bridge.
        var stopKey = new NativeListItem<string>("Key to stop the bridge", "Works in any window. The mod's own stop key is under Options, Keys.");
        showStopKeys = () =>
        {
            string[] taken = { settings.MenuKey.ToString(), settings.ToggleKey.ToString(), settings.AutopilotKey.ToString() };
            string now = config.StopKey;
            refreshing = true;
            stopKey.Clear();
            foreach (string key in BridgeConfig.StopKeys.Where(k => k == now || !taken.Contains(k, StringComparer.OrdinalIgnoreCase))) stopKey.Add(key);
            if (stopKey.Items.Contains(now)) stopKey.SelectedItem = now;
            refreshing = false;
        };
        showStopKeys();
        stopKey.ItemChanged += (_, e) => { if (!refreshing) Change(() => config.StopKey = e.Object); };
        menu.Add(stopKey);

        var allow = new NativeCheckboxItem("Allow incline control", "Lets the game MOVE THE REAL TREADMILL, within the limits below. Must also be turned on in the Incline menu.", config.InclineEnabled);
        allow.Activated += (_, _) =>
        {
            if (allow.Checked && !config.HasActivationCode) Notification.PostTicker("GTRunV: find or enter the activation code first.", true);
            else Change(() => config.InclineEnabled = allow.Checked);
            allow.Checked = config.InclineEnabled;
        };
        menu.Add(allow);
        Button(menu, "Find the activation code", "Stop the belt first. Tries the known codes on your treadmill, which can take a few minutes, saves the one that works and ALLOWS INCLINE CONTROL.", () =>
        {
            bridgeChanged = false; // it is started afresh anyway
            host.FindCode();
        });
        var code = Text(menu, "Activation code", "Needed for incline control only. Or let \"Find the activation code\" fill it in. Keep it secret.", () => config.HasActivationCode ? "Set" : "Not set",
            t => BridgeConfig.IsCode(t) && Change(() => config.SetActivationCode(t)), secret: true);

        showIncline = () =>
        {
            allow.Checked = config.InclineEnabled;
            code.AltTitle = config.HasActivationCode ? "Set" : "Not set";
        };

        Action refresh = () => { };
        void Limit(string title, string description, Func<double> get, Action<double> set, params double[] choices) =>
            refresh += BridgeNumber(title, description, get, v => { set(v); refresh(); }, choices);
        Limit("Incline: never below (%)", "The bridge's limit for every game. The Incline menu has the mod's own.", () => config.InclineMin, v => config.SetIncline(min: v), 0, 0.5, 1, 1.5, 2, 3);
        Limit("Incline: never above (%)", "The bridge's limit for every game. Try a low one first.", () => config.InclineMax, v => config.SetIncline(max: v), 1, 2, 3, 4, 5, 6, 8, 10, 12, 15);
        Limit("Incline: put back to (%)", "When you stop, or the game closes.", () => config.InclineReset, v => config.SetIncline(reset: v), 0, 0.5, 1, 1.5, 2, 3);

        Option(menu, "Log treadmill changes", "Records speed and mode changes in the logs folder beside the bridge's config.", settings.BridgeLog, v => { settings.BridgeLog = v; bridgeChanged = true; });
        Text(menu, "Port", "Press Insert afterwards to apply it.", () => settings.BridgePort.ToString(),
            t => int.TryParse(t, out int port) && port is >= 1 and <= 65535 && Set(() => settings.BridgePort = port));
    }

    Action BridgeNumber(string title, string description, Func<double> get, Action<double> set, params double[] choices) =>
        NumberItem(bridgeMenu, title, description, get, v => Change(() => set(v)), choices);

    /// Returns what shows the saved value again.
    Action NumberItem(NativeMenu menu, string title, string description, Func<double> get, Action<double> set, params double[] choices)
    {
        var item = new NativeListItem<double>(title, description, choices);
        void Refresh()
        {
            refreshing = true;
            double value = get();
            if (!item.Items.Contains(value)) item.Add(value); // from the file
            item.SelectedItem = value;
            refreshing = false;
        }
        Refresh();
        item.ItemChanged += (_, e) => { if (!refreshing) set(e.Object); };
        menu.Add(item);
        return Refresh;
    }

    /// Returns false if the file could not be written.
    bool Change(Action write)
    {
        try { write(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notification.PostTicker("GTRunV could not save the bridge's settings: " + e.Message, true);
            return false;
        }
        bridgeChanged = true;
        return true;
    }

    /// Call on every tick.
    void UpdateBridge()
    {
        if (host.Searches is var searches && searches != searchesSeen)
        {
            searchesSeen = searches;
            showIncline();
        }
        if (bridgeMenu.Visible)
        {
            string status = bridgeStatus();
            // The full text goes below, as there is little room beside the title.
            if (statusItem.Description != status) (statusItem.Description, statusItem.AltTitle) = (status, Short(status));
        }
        else if (bridgeChanged)
        {
            bridgeChanged = false;
            if (settings.BridgeAutoStart || host.Running) host.Restart();
        }
    }
}

#include "ModMenu.h"

/// The Bridge menu. Its settings are kept in the bridge's own config file, except those for starting it.
namespace CyberRun
{
    void ModMenu::FillBridge()
    {
        auto& menu = bridgeMenu;
        // The full text goes below, as there is little room beside the title.
        MenuItem status("Status", "");
        status.value = [this] { return Short(actions.bridgeStatus()); };
        status.description = [this] { return actions.bridgeStatus() + ". The bridge reads the treadmill over Bluetooth. Close the iFit app first, as only one can connect."; };
        menu.items.push_back(std::move(status));
        Button(menu, "Start or restart the bridge", "Changes made here also restart it when you leave this menu.", [this] { bridgeChanged = false; host.Restart(); });
        Button(menu, "Stop the bridge", "Your character stops, but NOT THE BELT.", [this] { bridgeChanged = false; host.Stop(); });
        Option(menu, "Start automatically", "With the game, and when you follow the treadmill.", settings.bridgeAutoStart);
        Option(menu, "Simulated treadmill", "Pretend speeds, to try the mod without a treadmill.", settings.bridgeSimulate, [this] { bridgeChanged = true; });

        Pasted(menu, "Treadmill address", "Such as AA:BB:CC:DD:EE:FF. The bridge's \"ifit scan\" command finds it.", [this] { return bridge.address; }, [this](const std::string& pasted) {
            auto address = pasted;
            for (auto& c : address) if (c >= 'a' && c <= 'z') c -= 'a' - 'A';
            return BridgeConfig::IsAddress(address) && Changed(config.SetAddress(address));
        });
        BridgeNumber("Speed smoothing (seconds)", "Higher is steadier, lower reacts faster.", [this] { return bridge.smoothing; }, [this](double v) { return config.SetSmoothing(v); }, { 0, 0.5, 1, 1.5, 2, 3 });
        BridgeNumber("Signal lost after (seconds)", "Your character stops when there has been no reading for this long.", [this] { return bridge.lost; }, [this](double v) { return config.SetSignalLostAfter(v); }, { 1, 1.5, 2, 3, 4, 5 });
        BridgeNumber("Reading time limit (seconds)", "A reading that takes longer has failed.", [this] { return bridge.timeout; }, [this](double v) { return config.SetReadTimeout(v); }, { 1, 2, 3, 4, 5 });

        // Not one of the mod's own keys, or using that would stop the bridge.
        MenuItem stopKey("Key to stop the bridge", "Works in any window. The mod's own stop key is under Options, Keys.");
        stopKey.value = [this] { return "< " + bridge.stopKey + " >"; };
        stopKey.changed = [this](int by) {
            std::vector<std::string> free;
            for (auto& k : BridgeConfig::StopKeys)
                if (auto code = Keys::Find(k); k == bridge.stopKey || (code != settings.menuKey && code != settings.toggleKey && code != settings.autopilotKey && code != settings.forwardKey && code != settings.sprintKey)) free.push_back(k);
            if (free.empty()) return;
            int count = int(free.size()), at = int(std::ranges::find(free, bridge.stopKey) - free.begin()) % count;
            Changed(config.SetStopKey(free[size_t((at + by + count) % count)]));
        };
        menu.items.push_back(std::move(stopKey));

        menu.items.push_back(MenuItem::Switch("Allow incline control", "Lets the game MOVE THE REAL TREADMILL, within the limits below. Must also be turned on in the Incline menu.", [this] { return bridge.incline; }, [this](bool on) {
            if (on && !bridge.code) notice("Find or enter the activation code first.");
            else Changed(config.SetInclineEnabled(on));
        }));
        Button(menu, "Find the activation code", "Stop the belt first. Tries the known codes on your treadmill, which can take a few minutes, saves the one that works and ALLOWS INCLINE CONTROL.", [this] {
            bridgeChanged = false; // it is started afresh anyway
            host.FindCode();
        });
        Pasted(menu, "Activation code", "Needed for incline control only. Or let \"Find the activation code\" fill it in. Keep it secret.", [this] { return std::string(bridge.code ? "Set" : "Not set"); },
            [this](const std::string& pasted) { return BridgeConfig::IsCode(pasted) && Changed(config.SetActivationCode(pasted)); });

        BridgeNumber("Incline: never below (%)", "The bridge's limit for every game. The Incline menu has the mod's own.", [this] { return bridge.min; }, [this](double v) { return config.SetIncline(v, {}, {}); }, { 0, 0.5, 1, 1.5, 2, 3 });
        BridgeNumber("Incline: never above (%)", "The bridge's limit for every game. Try a low one first.", [this] { return bridge.max; }, [this](double v) { return config.SetIncline({}, v, {}); }, { 1, 2, 3, 4, 5, 6, 8, 10, 12, 15 });
        BridgeNumber("Incline: put back to (%)", "When you stop, or the game closes.", [this] { return bridge.reset; }, [this](double v) { return config.SetIncline({}, {}, v); }, { 0, 0.5, 1, 1.5, 2, 3 });

        Option(menu, "Log treadmill changes", "Records speed and mode changes in the logs folder beside the bridge's config.", settings.bridgeLog, [this] { bridgeChanged = true; });
        Pasted(menu, "Port", "Restart the game afterwards to apply it.", [this] { return std::to_string(settings.bridgePort); }, [this](const std::string& pasted) {
            auto port = Text::Number(pasted);
            if (!port || *port != std::floor(*port) || *port < 1 || *port > 65535) return false;
            settings.bridgePort = int(*port);
            return true;
        });
        bridgeMenu.opening = [this] { ReadBridge(); };
    }

    void ModMenu::ReadBridge()
    {
        bridge = { config.Address(), config.StopKey(), config.Smoothing(), config.SignalLostAfter(), config.ReadTimeout(), config.InclineMin(), config.InclineMax(), config.InclineReset(),
            config.InclineEnabled(), config.HasActivationCode() };
    }

    void ModMenu::BridgeNumber(std::string title, std::string description, std::function<double()> get, std::function<bool(double)> set, std::vector<double> choices)
    {
        bridgeMenu.items.push_back(MenuItem::Choice<double>(std::move(title), std::move(description), std::move(get), [this, set](double v) { Changed(set(v)); },
            [](const double& v) { return Text::Show(v); }, std::move(choices)));
    }

    bool ModMenu::Changed(bool written)
    {
        if (!written) notice("Could not save the bridge's settings.");
        else bridgeChanged = true;
        ReadBridge();
        return written;
    }

    void ModMenu::UpdateBridge()
    {
        if (int now = host.Searches(); now != searches) searches = now, ReadBridge(); // it may have found the code
        if (!bridgeChanged || stack.Current() == &bridgeMenu) return;
        bridgeChanged = false;
        if (settings.bridgeAutoStart || host.Running()) host.Restart();
    }
}

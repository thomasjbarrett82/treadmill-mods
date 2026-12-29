#pragma once

#include <map>

#include "Core/BridgeConfig.h"
#include "Core/BridgeHost.h"
#include "Navigator.h"

namespace SkyRun
{
    /// The end of a text, if it is too long to show.
    inline std::string Short(const std::string& text) { return text.size() > 26 ? "..." + text.substr(text.size() - 23) : text; }

    /// The mod's menu: what is in it, and the keys that work it.
    class ModMenu
    {
    public:
        struct Actions
        {
            std::function<void(bool)> setActive;
            std::function<bool()> isActive;
            std::function<void()> discard, measure;
            std::function<std::string()> bridgeStatus;
        };
        ModMenu(ModSettings& settings, Navigator& navigator, Overlay& overlay, BridgeConfig& config, BridgeHost& host, Actions actions);
        ModMenu(const ModMenu&) = delete;

        /// Returns true if the menu has used this key.
        bool TakeKey(std::uint32_t key, bool shift, bool control, bool alt);
        void ReleaseKey(std::uint32_t key) { if (key == repeating) repeating = 0; }
        /// Whether the user is typing, so that no key may reach the game.
        bool Typing() const { return stack.Entry(); }
        void Hide();
        void Toggle();
        /// Call on every tick.
        void Process();

    private:
        void Repeat();
        void Key(MenuPage& menu, const std::string& title, std::uint32_t& key);
        void SubMenu(MenuPage& menu, std::string title, std::string description, MenuPage& to);
        void Button(MenuPage& menu, std::string title, std::string description, std::function<void()> action);
        void Option(MenuPage& menu, std::string title, std::string description, bool& value, std::function<void()> then = {});
        void Number(MenuPage& menu, std::string title, std::string description, double& value, std::vector<double> choices, std::function<void()> then = {});
        /// An option that is typed. set returns false to refuse the text.
        void Typed(MenuPage& menu, std::string title, std::string description, std::function<std::string()> get, std::function<bool(const std::string&)> set, bool secret = false);
        void FillPlaces();
        void FillCourses();
        void AddCourse(const Course& course, int index, std::string note);
        void FillAdvanced();
        void FillBridge();
        void BridgeNumber(std::string title, std::string description, std::function<double()> get, std::function<bool(double)> set, std::vector<double> choices);
        /// Notes whether the bridge's file could be written.
        bool Changed(bool written);
        void UpdateBridge();
        void SetControl();

        ModSettings& settings;
        Navigator& navigator;
        Overlay& overlay;
        BridgeConfig& config;
        BridgeHost& host;
        Actions actions;
        MenuStack stack;
        MenuPage main{ "SkyRun" }, courses{ "Courses" }, options{ "Options" }, incline{ "Incline control" }, camera{ "Look around on autopilot" }, places{ "Jump to a place" },
            world{ "Weather and time of day" }, keys{ "Keys" }, advanced{ "Advanced" }, bridgeMenu{ "Bridge" };
        std::function<void(std::uint32_t)> takeKey; // waiting for a new key to be pressed
        std::function<void()> next;                 // what to do in the next tick: a teleport must not happen while the game reads the keys
        std::uint32_t repeating = 0;
        Stopwatch sinceRepeat;
        bool repeated = false, textInput = false;
        bool bridgeChanged = false; // restart it when the user leaves the menu
        // The bridge's file is not read in every frame.
        struct { std::string address, stopKey; double smoothing, lost, timeout, min, max, reset; bool incline, code; } bridge{};
        void ReadBridge();
        int searches = 0;
        std::map<std::string, std::string> notes; // shown instead of an item's value
    };
}

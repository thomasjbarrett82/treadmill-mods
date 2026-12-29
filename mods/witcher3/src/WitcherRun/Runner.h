#pragma once

#include <set>

#include "Core/BridgeClient.h"
#include "Core/BridgeSession.h"
#include "ModMenu.h"

namespace WitcherRun
{
    /// Moves the player on foot at the treadmill's pace. Knows the game only through GameState and Orders.
    class Runner
    {
    public:
        /// game: the folder with "content" and "bin" in it.
        Runner(const Input& input, const std::filesystem::path& game);
        Runner(const Runner&) = delete;

        /// Every frame, from the script: takes a GameState and answers with Orders, both as JSON.
        std::string Tick(std::string_view state);

    private:
        void Step(const GameState& state, Orders& orders);
        void TakeKeys(const GameState& state);
        void Press(std::uint32_t key);
        void SetActive(bool on);
        void Loading();
        void CourseFinished(const std::string& name);
        void Notice(std::string text) { notices.push_back(std::move(text)); }
        std::string BridgeStatus() const;
        std::string InclineStatus(const std::optional<Telemetry>& data) const;
        std::string HudText(const std::optional<Telemetry>& data, bool canMove) const;

        const Input& input;
        std::vector<std::string> notices;
        ModSettings settings;
        BridgeClient bridge;
        BridgeConfig config;
        BridgeHost host;
        BridgeSession session;
        Mover mover;
        Navigator navigator;
        ModMenu menu;
        PaceSelector pace;
        std::set<std::uint32_t> held;
        double metres = 0, seconds = 0; // of this walk, as the bridge last said
        bool active = false, broken = false, loaded = false;
    };
}

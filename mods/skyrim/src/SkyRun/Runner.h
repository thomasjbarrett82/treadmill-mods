#pragma once

#include <set>

#include "Core/BridgeClient.h"
#include "Core/BridgeSession.h"
#include "Core/SpeedTest.h"
#include "ModMenu.h"

namespace SkyRun
{
    /// Moves the player on foot at the treadmill's pace.
    class Runner
    {
    public:
        Runner();
        Runner(const Runner&) = delete;

        /// Every frame of play. The game does not call it while paused.
        void Tick(double elapsed);
        /// Returns true if the game must not see this key.
        bool KeyDown(std::uint32_t key);
        void KeyUp(std::uint32_t key);
        bool Typing() const { return menu.Typing(); }
        void UserLooked() { navigator.UserLooked(); }
        /// Another game is being loaded.
        void Loading();

    private:
        void Step(double elapsed);
        void SetActive(bool on);
        void CourseFinished(const std::string& name);
        void UseSpeeds();
        void StartSpeedTest();
        void MeasureSpeeds(double elapsed, bool canMove);
        std::string BridgeStatus() const;
        std::string InclineStatus(const std::optional<Telemetry>& data) const;
        std::string HudText(const std::optional<Telemetry>& data, bool canMove) const;

        ModSettings settings;
        Overlay overlay;
        BridgeClient bridge;
        BridgeConfig config;
        BridgeHost host;
        BridgeSession session;
        Mover mover;
        Navigator navigator;
        ModMenu menu;
        PaceSelector pace;
        std::set<std::uint32_t> held;
        std::optional<SpeedTest> speedTest;
        double metres = 0, seconds = 0; // of this walk, as the bridge last said
        bool active = false, broken = false;
    };
}

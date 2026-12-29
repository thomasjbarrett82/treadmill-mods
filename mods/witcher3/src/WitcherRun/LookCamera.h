#pragma once

#include <map>

#include "Core/Frame.h"
#include "Core/LookAround.h"
#include "Settings.h"

namespace WitcherRun
{
    /// Turns the game's camera on autopilot: behind Geralt, with a glance aside now and then. He walks on, because the autopilot
    /// says which way he goes wherever the camera points. The player's mouse always comes first.
    class LookCamera
    {
    public:
        LookCamera(const ModSettings& settings, std::function<void(const std::string&)> log) : settings(settings), log(std::move(log)) {}

        /// What there is to see in this land.
        void See(std::vector<Sight> all) { Stop(), views.clear(), asked = nullptr, look = LookAround(std::random_device()()), sights = std::move(all); }

        /// Call every frame. steered: whether the autopilot steers, and the way is clear.
        void Update(const GameState& state, bool steered, Orders& orders);
        /// Gives the camera back to the game.
        void Stop();

    private:
        void AskForView(const GameState& state, Orders& orders);

        const ModSettings& settings;
        const std::function<void(const std::string&)> log;
        LookAround look{ std::random_device()() };
        std::vector<Sight> sights;
        std::string logged;
        double sinceLooked = 1e9;
        std::optional<double> behind; // Geralt's heading, smoothed
        double sinceRaised = 1e9;

        // The game answers one question at a time, so the sights nearby are asked about in turn, and the answers are kept.
        struct Answer { bool clear = false; double age = 1e9; };
        std::map<const Sight*, Answer> views;
        const Sight* asked = nullptr;
        int asks = 0;
        double sinceAsk = 0;
    };
}

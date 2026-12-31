#pragma once

#include <map>

#include "Core/Frame.h"
#include "Core/LookAround.h"
#include "Core/SteadyView.h"
#include "Settings.h"

namespace CyberRun
{
    /// Turns V's eyes while the body walks on: the game's camera is a part of its own, fixed to the body, which can be turned.
    class LookCamera
    {
    public:
        LookCamera(const ModSettings& settings, std::function<void(const std::string&)> log, std::function<void(std::string)> notice)
            : settings(settings), log(std::move(log)), notice(std::move(notice)) {}

        /// Call every frame. steered: whether the autopilot steers. clear: also that the way is clear.
        void Update(const GameState& state, bool steered, bool clear, double speed, Orders& orders);
        /// Straight ahead at once, without waiting for the next frame.
        void Stop();

    private:
        void AskForView(const GameState& state, double ahead, Orders& orders);
        void CheckWay(const GameState& state, double speed, double side);

        const ModSettings& settings;
        const std::function<void(const std::string&)> log;
        const std::function<void(std::string)> notice;
        LookAround look{ std::random_device()() };
        SteadyView steady;
        std::string logged;

        // The game answers one question at a time, so the sights nearby are asked about in turn, and the answers are kept.
        struct View { bool clear = false; double age = 1e9; };
        std::map<const Sight*, View> views;
        const Sight* asked = nullptr;
        int asks = 0;
        double sinceAsk = 0;

        // Whether the body really walks straight on while we look aside.
        std::optional<Vec3> from;
        double watched = 0, facing = 0;
        int astray = 0;
        bool failed = false;
    };
}

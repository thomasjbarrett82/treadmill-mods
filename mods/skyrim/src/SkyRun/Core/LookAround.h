#pragma once

#include <deque>
#include <functional>
#include <random>
#include <span>

#include "Core/Places.h"

namespace SkyRun
{
    /// Decides where the camera looks while the autopilot walks: ahead, with a slow glance to the left, to the right, up or
    /// at a sight now and then, as a walker would look around. Angles are in degrees; a pitch above 0 looks up.
    class LookAround
    {
    public:
        /// About how long a turn takes.
        static constexpr double TurnSeconds = 4;

        explicit LookAround(unsigned seed) : random(seed) {}

        /// Without glances it only looks ahead, and gives the camera back sooner after the user has moved it.
        bool glances = true;
        double every = 20, hold = 5, sideAngle = 45, upAngle = 20;
        /// What there is to see, or nothing. The walker's eyes are at eye.
        std::span<const Sight> sights;
        Vec3 eye;
        /// Whether nothing blocks the view. Asked only when a glance begins.
        std::function<bool(const Sight&)> inView = [](const Sight&) { return true; };

        struct Aim { double heading, pitch; };
        /// Call every frame with the walker's heading and where the camera points. Returns where to point the camera, or
        /// none to leave it alone.
        std::optional<Aim> Update(double elapsed, double walker, Aim camera, bool userIsLooking);
        /// Forget everything: the autopilot has stopped.
        void Stop() { running = yielded = false, target = nullptr; }
        /// The sight being looked at.
        const Sight* Target() const { return target; }

    private:
        double Wait() const { return glances ? every : std::min(every, 5.0); }
        void LookAhead() { glancing = false, side = up = 0, target = nullptr; }
        void Glance(double walker);
        double Weight(const Sight& s, double walker) const;
        std::pair<double, double> Direction(const Sight& s, double walker) const;

        std::mt19937 random;
        std::deque<const Sight*> seen;
        const Sight* target = nullptr;
        double time = 0, side = 0, up = 0;
        bool glancing = false, running = false, yielded = false;
        double heading = 0, headingSpeed = 0, pitch = 0, pitchSpeed = 0;
        double body = 0, bodySpeed = 0; // the walker's heading, smoothed: far from the real one = turning a corner
    };
}

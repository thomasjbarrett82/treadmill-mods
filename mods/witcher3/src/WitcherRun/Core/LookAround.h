#pragma once

#include <deque>
#include <functional>
#include <random>
#include <span>

#include "Core/Places.h"

namespace WitcherRun
{
    /// Decides where the player looks while the autopilot walks: ahead, with a slow glance to the left, to the right, up or at a
    /// sight now and then, as a walker would look around. Angles are in degrees, from where the body faces.
    class LookAround
    {
    public:
        /// About how long a turn takes.
        static constexpr double TurnSeconds = 4;

        explicit LookAround(unsigned seed) : random(seed) {}

        double every = 20, hold = 5, sideAngle = 45, upAngle = 20;
        /// What there is to see, or nothing. The walker's eyes are at eye.
        std::span<const Sight> sights;
        Vec3 eye;
        /// Whether nothing blocks the view. Asked only when a glance begins.
        std::function<bool(const Sight&)> inView = [](const Sight&) { return true; };

        /// side: to the right. up: above the horizon.
        struct Aim { double side = 0, up = 0; };
        /// Call every frame with the walker's heading. Without active, or while the user moves the mouse, it soon looks straight
        /// ahead. The wait for the next glance starts again after the mouse, and only pauses without active.
        Aim Update(double elapsed, double walker, bool active, bool userIsLooking);
        /// Straight ahead at once.
        void Stop();
        /// The sight being looked at.
        const Sight* Target() const { return target; }
        /// How strongly a sight attracts from here, 0 = not at all.
        double Weight(const Sight& s, double walker) const;

    private:
        void LookAhead() { glancing = false, side = up = 0, target = nullptr; }
        void Glance(double walker);
        std::pair<double, double> Direction(const Sight& s, double walker) const;

        std::mt19937 random;
        std::deque<const Sight*> seen;
        const Sight* target = nullptr;
        double time = 0, side = 0, up = 0;
        bool glancing = false, running = false;
        Aim now;
        double sideSpeed = 0, upSpeed = 0;
        double body = 0, bodySpeed = 0; // the walker's heading, smoothed: far from the real one = turning a corner
    };
}

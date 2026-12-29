#pragma once

#include "Core/Frame.h"
#include "Settings.h"

namespace WitcherRun
{
    /// Moves Geralt: says which way he goes, whether he walks, runs or sprints, and how fast his animations run. The game does the
    /// rest as if someone held a controller, so steps, collisions and stairs are its own.
    class Mover
    {
    public:
        explicit Mover(const ModSettings& settings) : settings(settings) {}

        /// Call at the start and at the end of each frame.
        void Begin(const GameState& state);
        void Finish(Orders& orders);

        /// These are for this frame only: without them the player has the normal controls.
        void Walk(const PaceSelector& pace);
        /// Goes this way, instead of where the camera points.
        void Face(double heading) { face = heading; }

        void Teleport(const Vec3& at, double heading);
        /// Whether the place we jumped to is still being loaded.
        bool Arriving() const { return arriving.has_value(); }
        void ForgetJump() { arriving.reset(), jump.reset(); }

        const GameState& Now() const { return now; }
        /// How fast Geralt really moves, in metres per second.
        double Speed() const { return speed; }
        std::string Describe() const;

    private:
        const ModSettings& settings;
        GameState now;
        StrideKeeper keeper;
        std::optional<double> wanted, face;
        Gait gait = Gait::Stopped;
        double rate = 1, sinceRate = 0, speed = 0;
        std::optional<Vec3> last;
        std::optional<Orders::Jump> arriving, jump;
        double sinceJump = 0, sinceArrival = 0;
    };
}

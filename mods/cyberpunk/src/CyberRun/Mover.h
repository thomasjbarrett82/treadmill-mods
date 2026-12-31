#pragma once

#include "Core/Frame.h"
#include "Settings.h"

namespace CyberRun
{
    /// Moves the player: holds the game's own keys, sets how fast that is, and turns with the mouse. The game then does the
    /// rest as if someone played it, so steps, collisions and stairs are its own.
    class Mover
    {
    public:
        Mover(Input& input, const ModSettings& settings) : input(input), settings(settings) {}

        /// Call at the start and at the end of each frame.
        void Begin(const GameState& state);
        void Finish(Orders& orders);

        /// These are for this frame only: without them the player has the normal controls.
        void Walk(const PaceSelector& pace);
        /// Turns towards this heading.
        void Face(double heading) { face = heading; }

        void Teleport(const Vec3& at, double heading);
        /// Whether the place we jumped to is still being loaded.
        bool Arriving() const { return arriving.has_value(); }
        void ForgetJump() { arriving.reset(), jump.reset(); }

        const GameState& Now() const { return now; }
        /// How fast the player really moves, in metres per second.
        double Speed() const { return speed; }
        /// Whether the game takes no keys and no mouse at the moment.
        bool Deaf() const { return reaction.Deaf(); }
        std::string Describe() const;

    private:
        Input& input;
        const ModSettings& settings;
        GameState now;
        SpeedKeeper keeper;
        SprintKey sprintKey;
        Steering steering;
        Reaction reaction;
        std::optional<double> wanted, face;
        bool sprint = false;
        double add = 0, sinceAdd = 0, speed = 0;
        std::optional<Vec3> last;
        std::optional<Orders::Jump> arriving, jump;
        double sinceJump = 0, sinceArrival = 0;
    };
}

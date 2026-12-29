#pragma once

#include "Core/Basics.h"

namespace CyberRun
{
    enum class Gait { Stopped, Walk, Jog, Sprint };
    std::string_view Name(Gait gait);

    /// Chooses how the character should move for a given belt speed.
    class PaceSelector
    {
    public:
        /// lively: jog and sprint faster in the game than on the belt.
        void Update(double beltMph, bool lively);
        Gait Current() const { return gait; }
        /// The speed the character should have in the game, in metres per second.
        double GameMps() const { return mps; }

    private:
        Gait gait = Gait::Stopped;
        double mps = 0;
    };

    /// Works out what to add to the character's top speed, which the game keeps in metres per second. Holding "forward" then
    /// gives that speed. Anything else that changes the top speed, such as perks or a drawn weapon, is allowed for, and what
    /// is left of the difference is corrected from the speed that is measured.
    class SpeedKeeper
    {
    public:
        /// top: the game's top speed now, of which added is ours. measured: over the ground. Returns what to add.
        double Update(double elapsed, double wanted, double top, double added, double measured);
        void Reset() { steady = 0, average = 0; }
        double Correction() const { return correction; }

    private:
        double correction = 1, steady = 0, average = 0, last = 0;
    };

    /// Works the sprint key. It is a switch for some players and has to be held by others, depending on their settings, and
    /// the game ends a sprint by itself now and then. So it looks at whether the character sprints, and tries again.
    class SprintKey
    {
    public:
        /// Returns whether the key should be down.
        bool Update(double elapsed, bool wanted, bool sprinting);
        void Reset() { down = false, time = 0; }

    private:
        void Set(bool on) { down = on, time = 0; }
        bool down = false;
        double time = 0;
    };

    /// Turns the character with the mouse, as the game has no other smooth way. How far it turns for each count depends on the
    /// player's mouse settings, so that is learnt from what happens.
    class Steering
    {
    public:
        /// Returns how far to move the mouse, in counts, to the right.
        int Update(double elapsed, double heading, double wanted);
        /// Call when not steering.
        void Pause() { began = false; }
        double DegreesPerCount() const { return perCount; }

    private:
        double perCount = 0.05; // too much rather than too little: the first turn is then slow, not wild
        double rest = 0, last = 0, turned = 0, sent = 0, window = 0;
        bool began = false;
        int wrongWay = 0;
    };
}

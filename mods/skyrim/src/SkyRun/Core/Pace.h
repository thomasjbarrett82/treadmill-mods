#pragma once

#include "Core/Basics.h"

namespace SkyRun
{
    enum class Gait { Stopped, Walk, Jog, Sprint };
    std::string_view Name(Gait gait);

    /// Chooses how the character should move for a given belt speed.
    class PaceSelector
    {
    public:
        /// The game's own speed for each gait in mph: 80.1, 370 and 500 units a second in its files. The speed test measures it.
        static constexpr double DefaultWalk = 2.56, DefaultJog = 11.83, DefaultSprint = 15.98;
        double walkMph = DefaultWalk, jogMph = DefaultJog, sprintMph = DefaultSprint;

        void Update(double beltMph);
        /// For the speed test.
        void Hold(Gait g, double r) { gait = g, rate = r; }

        Gait Current() const { return gait; }
        /// What to multiply the character's own speed by.
        double Rate() const { return rate; }
        /// The character's speed in the game in metres per second.
        double GameMps() const { return gait == Gait::Stopped ? 0 : Natural() * rate / MphPerMps; }

    private:
        double Natural() const { return gait == Gait::Walk ? walkMph : gait == Gait::Jog ? jogMph : sprintMph; }
        Gait gait = Gait::Stopped;
        double rate = 1;
    };
}

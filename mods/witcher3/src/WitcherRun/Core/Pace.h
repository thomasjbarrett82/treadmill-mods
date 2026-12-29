#pragma once

#include "Core/Basics.h"

namespace WitcherRun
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

    /// Works out how fast Geralt's animations must run. In this game the animation moves him, so half the animation speed is
    /// half the speed over the ground. How far a gait goes by itself is learnt from the speed that is measured.
    class StrideKeeper
    {
    public:
        /// rate: how fast the animations run now, 1 = as the game made them. measured: metres per second over the ground.
        /// Returns the rate to use.
        double Update(double elapsed, Gait now, double wanted, double rate, double measured);
        void Reset() { steady = 0; }
        /// Metres per second at rate 1.
        double Own(Gait which) const { return own[size_t(which)]; }
        static constexpr double Slowest = 0.15, Fastest = 2.2;

    private:
        double own[4]{ 1, 1.7, 4.4, 7 }; // about right until it has learnt better
        double steady = 0, average = 0, averageRate = 1, last = 0;
        Gait gait = Gait::Stopped;
    };
}

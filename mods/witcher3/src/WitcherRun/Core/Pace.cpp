#include "Core/Pace.h"

namespace WitcherRun
{
    // The user's definition: walk up to 4.0 mph, jog from 4.1, sprint from 8.0. The console moves in 0.1 mph steps, so
    // switch halfway, with hysteresis much smaller than a step.
    static constexpr double JogFrom = 4.05, SprintFrom = 7.95, Hysteresis = 0.02;

    std::string_view Name(Gait gait)
    {
        switch (gait)
        {
            case Gait::Walk: return "Walk";
            case Gait::Jog: return "Jog";
            case Gait::Sprint: return "Sprint";
            default: return "Stopped";
        }
    }

    /// "Lively" speeds, chosen by the user for GTA V: walking matches the belt, but jogging and sprinting are faster in
    /// the game.
    static double Lively(double belt, Gait gait)
    {
        switch (gait)
        {
            case Gait::Jog: return 7.4 + (belt - 4.1) * (9.5 - 7.4) / (7.9 - 4.1);
            case Gait::Sprint: return 12.7 + (belt - 8.0) * (15.8 - 12.7) / (12.0 - 8.0);
            default: return belt;
        }
    }

    void PaceSelector::Update(double beltMph, bool lively)
    {
        if (beltMph <= 0) { gait = Gait::Stopped, mps = 0; return; }
        bool sprint = beltMph >= SprintFrom - (gait == Gait::Sprint ? Hysteresis : 0);
        bool jog = beltMph >= JogFrom - (gait >= Gait::Jog ? Hysteresis : 0);
        gait = sprint ? Gait::Sprint : jog ? Gait::Jog : Gait::Walk;
        mps = (lively ? Lively(beltMph, gait) : beltMph) / MphPerMps;
    }

    double StrideKeeper::Update(double elapsed, Gait now, double wanted, double rate, double measured)
    {
        auto& mine = own[size_t(now)];
        // Learn only at an even pace on open ground: not while speeding up or changing gait, and not against a wall.
        bool even = now == gait && std::abs(wanted - last) < 0.05 && measured > mine * rate * 0.4 && measured < mine * rate * 2.5;
        gait = now, last = wanted;
        if (!even) steady = 0, average = measured, averageRate = rate;
        steady += elapsed;
        average += (measured - average) * std::min(1.0, elapsed * 3);
        averageRate += (rate - averageRate) * std::min(1.0, elapsed * 3);
        if (steady > 1.5 && average > 0.05) mine = std::clamp(mine + (average / averageRate - mine) * std::min(1.0, elapsed), 0.5, 12.0);
        return std::clamp(wanted / mine, Slowest, Fastest);
    }
}

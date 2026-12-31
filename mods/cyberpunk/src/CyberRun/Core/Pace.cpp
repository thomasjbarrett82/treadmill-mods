#include "Core/Pace.h"

namespace CyberRun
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

    double SpeedKeeper::Update(double elapsed, double wanted, double top, double added, double measured)
    {
        // Learn only at an even pace on open ground: not while speeding up, and not against a wall.
        bool even = std::abs(wanted - last) < 0.05 && measured > wanted * 0.5 && measured < wanted * 2;
        last = wanted;
        if (!even) steady = 0, average = measured;
        steady += elapsed;
        average += (measured - average) * std::min(1.0, elapsed * 3);
        if (steady > 2 && average > 0.05) correction = std::clamp(correction * (1 + (wanted / average - 1) * std::min(1.0, elapsed * 0.5)), 0.6, 1.7);
        return std::max(wanted * correction, 0.1) - (top - added);
    }

    bool SprintKey::Update(double elapsed, bool wanted, bool sprinting)
    {
        constexpr double Tap = 0.12, Wait = 0.8, Settle = 0.2, Longest = 0.3;
        time += elapsed;
        if (pause && (wanted || !sprinting || time > Longest)) pause = false, time = Settle - Wait; // if it did not help, not again at once
        if (wanted)
        {
            if (!down && (sprinting ? false : time > Tap)) Set(true);
            else if (down && !sprinting && time > Wait) Set(false); // it did not work: press again
        }
        else if (down) { if (time > Tap) Set(false); }
        else if (sprinting && !pause && time > Settle) pause = true, time = 0; // letting go of the key was not enough
        return down;
    }

    int Steering::Update(double elapsed, double heading, double wanted)
    {
        if (!began) began = true, last = heading, turned = sent = window = rest = 0;
        turned += Angle::Difference(heading, last);
        last = heading;
        window += elapsed;
        // The turn shows a few frames after the mouse moves, which matters little over this long.
        if (window > 0.3)
        {
            if (std::abs(sent) >= 15 && std::abs(turned) > 0.3)
            {
                double seen = turned / sent;
                bool same = seen * perCount > 0;
                wrongWay = same ? 0 : wrongWay + 1;
                double size = std::clamp(std::abs(seen), 0.002, 1.0);
                if (same) perCount += (std::copysign(size, perCount) - perCount) * 0.4, learnt = std::abs(perCount);
                else if (wrongWay >= 3) perCount = std::copysign(size, seen), wrongWay = 0; // the mouse is set to go the other way
            }
            // Hardly moved. Once we know better, the game is more likely not to listen: then the next turn would be wild.
            else if (std::abs(sent) >= 15) perCount = std::copysign(std::max({ std::abs(perCount) * 0.7, learnt * 0.6, 0.002 }), perCount);
            turned = sent = window = 0;
        }
        double off = Angle::Difference(wanted, heading);
        if (std::abs(off) < 0.4) { rest = 0; return 0; }
        // Sharp turns quickly, small ones gently.
        double rate = std::clamp(off * 3, -200.0, 200.0);
        rest += rate * std::min(elapsed, 0.05) / perCount;
        rest = std::clamp(rest, -400.0, 400.0);
        int counts = int(rest);
        rest -= counts;
        sent += counts;
        return counts;
    }

    void Reaction::Update(double elapsed, double heading, double speed, bool trying)
    {
        if (!trying) return Reset();
        if (!began) began = true, from = heading;
        trust -= elapsed;
        if (speed > 0.1 || std::abs(Angle::Difference(heading, from)) > 0.3) from = heading, still = 0, trust = Trust;
        else if (trust <= 0) still += elapsed;
    }

    double Reaction::Probe() const
    {
        // Seldom once we know, as the mouse may be in use elsewhere.
        if (still < Suspicious || (Deaf() && std::fmod(still, 5) > 0.3)) return 0;
        return std::fmod(still, 1) < 0.5 ? 6 : -6;
    }
}

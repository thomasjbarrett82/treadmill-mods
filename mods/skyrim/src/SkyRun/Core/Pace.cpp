#include "Core/Pace.h"

namespace SkyRun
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
    /// the game, because at true speed those animations play in slow motion. Skyrim's own speeds are nearly the same as GTA's.
    static double GameMph(double belt, Gait gait)
    {
        switch (gait)
        {
            case Gait::Jog: return 7.4 + (belt - 4.1) * (9.5 - 7.4) / (7.9 - 4.1);
            case Gait::Sprint: return 12.7 + (belt - 8.0) * (15.8 - 12.7) / (12.0 - 8.0);
            default: return belt;
        }
    }

    void PaceSelector::Update(double beltMph)
    {
        if (beltMph <= 0) { gait = Gait::Stopped, rate = 1; return; }
        bool sprint = beltMph >= SprintFrom - (gait == Gait::Sprint ? Hysteresis : 0);
        bool jog = beltMph >= JogFrom - (gait >= Gait::Jog ? Hysteresis : 0);
        gait = sprint ? Gait::Sprint : jog ? Gait::Jog : Gait::Walk;
        rate = std::clamp(GameMph(beltMph, gait) / Natural(), 0.1, 2.0);
    }
}

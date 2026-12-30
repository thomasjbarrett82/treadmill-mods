#pragma once

#include "Core/Course.h"
#include "Core/Guide.h"
#include "Settings.h"

/// The mod whose courses these are, for the shared part of the course builder.
namespace Mod = CyberRun;
namespace CourseBuilder
{
    using namespace Mod;

    /// Where the autopilot walks if not by the shortest way.
    inline constexpr auto Usual = Mod::WalkOn::Pavements;

    /// Of the game's own units, in which courses are saved, to a metre. The builder itself counts in metres.
    inline constexpr double Scale = 1;

    /// The character's speed in metres per second.
    inline double GameMps(double beltMph, const ModSettings& settings)
    {
        PaceSelector pace;
        pace.Update(beltMph, settings.lively);
        return pace.GameMps();
    }
}

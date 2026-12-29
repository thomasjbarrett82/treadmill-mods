#pragma once

#include "Core/Basics.h"

namespace WitcherRun
{
    /// One line from the bridge. See protocol/README.md.
    struct Telemetry
    {
        double speedMps = 0;
        bool stale = true;
        std::optional<double> inclinePct;
        /// The bridge will accept incline requests.
        bool canIncline = false;
        /// How the bridge is getting on with the treadmill, such as "connecting".
        std::string status;
        /// The walk so far, or none while the bridge has none.
        std::optional<double> sessionM, sessionS;
        double slopePct = 0;
        /// The incline that practice mode would have set.
        std::optional<double> practicePct;
        /// Something to tell the player. Repeated for a few seconds.
        std::string notice;

        /// None if the line is damaged or makes no sense.
        static std::optional<Telemetry> Parse(std::string_view line);
    };
}

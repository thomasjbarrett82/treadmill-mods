#include "Core/SteadyView.h"

namespace CyberRun
{
    // About how long the view takes to follow: a small turn is mostly a step aside and soon over, a large one is a corner.
    static constexpr double SmallSeconds = 3, LargeSeconds = 1.2, BackSeconds = 0.4;
    static constexpr double Small = 20, Large = 50; // degrees
    static constexpr double Most = 60;                        // degrees that the body may be ahead, as when it turns back

    double SteadyView::Update(double elapsed, double heading, bool active)
    {
        if (!began)
        {
            if (!active) return 0;
            began = true, view = heading, speed = 0;
        }
        // A critically damped spring: it does not overshoot.
        double offset = Angle::Difference(view, heading), large = std::clamp((std::abs(offset) - Small) / (Large - Small), 0.0, 1.0);
        double w = 2 / (active ? std::lerp(SmallSeconds, LargeSeconds, large) : BackSeconds), fade = std::exp(-w * elapsed);
        double push = (speed + w * offset) * elapsed;
        speed = (speed - w * push) * fade;
        offset = std::clamp((offset + push) * fade, -Most, Most);
        if (std::abs(offset) < 0.1 && std::abs(speed) < 0.5) offset = speed = 0;
        view = heading + offset;
        if (!active && offset == 0) began = false;
        return offset;
    }
}

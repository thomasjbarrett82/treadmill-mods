#pragma once

#include "Core/Basics.h"

namespace CyberRun
{
    /// Keeps the view calm while the autopilot turns the body this way and that, as a walker's eyes do: they stay on the way,
    /// and follow a real change of direction smoothly.
    class SteadyView
    {
    public:
        /// Call every frame with the body's heading. Returns where to look, in degrees to the right of it. Without active the
        /// view soon is in line with the body again.
        double Update(double elapsed, double heading, bool active);
        void Stop() { began = false, view = speed = 0; }

    private:
        bool began = false;
        double view = 0, speed = 0; // a heading, and degrees per second
    };
}

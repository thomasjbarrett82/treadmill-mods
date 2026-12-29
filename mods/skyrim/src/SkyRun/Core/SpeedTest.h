#pragma once

#include <vector>

#include "Core/Pace.h"

namespace SkyRun
{
    /// Measures how fast the character walks, jogs and sprints by itself, which the pace is calculated from. Each gait is
    /// also tried slowed down, to see whether the speed does as it is told.
    class SpeedTest
    {
    public:
        /// Call every frame with the time since the last one and where the character is, in the game's units.
        void Update(double elapsed, double x, double y);

        bool Done() const { return speeds.size() == 6; }
        Gait CurrentGait() const;
        double Rate() const;
        std::string Progress() const;

        double Walk() const { return speeds[0]; }
        double Jog() const { return speeds[2]; }
        double Sprint() const { return speeds[4]; }
        /// Empty if the result makes sense, or what is wrong with it.
        std::string Problem() const;
        /// Whether the character slows down as much as it should.
        bool Proportional() const;
        std::string Csv() const;

    private:
        std::vector<double> speeds; // mph, one for each step done
        double time = 0, units = 0, lastX = 0, lastY = 0;
        bool begun = false;
    };
}

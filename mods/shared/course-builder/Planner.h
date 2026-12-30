#pragma once

#include "Game.h"

namespace CourseBuilder
{
    /// The way from one waypoint to the next.
    struct Leg
    {
        std::vector<Vec3> line;
        double metres = 0;
        /// Why the autopilot cannot get there, or empty.
        std::string problem;
        /// What may go wrong, or empty.
        std::string warning;

        /// As the autopilot would go.
        static Leg Find(const World& world, const Vec3& from, const WayPoint& to, WalkOn walkOn);
    };

    /// A whole course in figures.
    struct Profile
    {
        struct Point { double metres; Vec3 at; };
        std::vector<Point> points; // evenly spaced, for a chart
        double metres = 0, climb = 0, descent = 0;
        double steepest = 0; // in percent over 20 m, as the mod measures it; negative downhill

        static Profile Of(const std::vector<Vec3>& line);
        static constexpr int MostPoints = 600;
    };

    struct Snapped
    {
        Vec3 at;
        /// Whether one can walk there from the start.
        bool connected = true;
    };

    /// Where a click on the map means. exact: right there, not on the nearest road. from: must be within reach of this place, if possible.
    /// height: of the places around it, for where streets lie above each other.
    std::optional<Snapped> Snap(const World& world, double x, double y, bool exact, const std::optional<Vec3>& from, std::optional<double> height = {});

    /// The streets above and below each other at a place, from the lowest one up. from: as for Snap.
    std::vector<Vec3> Levels(const WalkMap& map, const Vec3& at, const std::optional<Vec3>& from);
}

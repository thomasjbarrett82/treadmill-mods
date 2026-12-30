#pragma once

#include <map>
#include <optional>
#include <vector>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// A person or a beast near us.
    struct Walker
    {
        int id = 0; // the same one as long as it is near
        Vec3 at;
        double radius = 0.4;
    };

    /// What the script finds around us, some times a second.
    struct Surroundings
    {
        /// Directions in which it tries whether one can walk: so many, so far apart, with the one asked for in the middle.
        static constexpr int Rays = 11;
        static constexpr double Apart = 15;

        std::vector<Walker> walkers;
        /// The part of the way that is free in each direction: 0, 0.5 or 1. Empty if unknown.
        std::vector<double> free;
    };

    /// Turns the autopilot a little aside in time, to pass people, beasts, carts and so on instead of walking into them.
    class Sidestep
    {
    public:
        struct Question { double heading, reach, range; };

        void Reset() { *this = {}; }
        /// Every frame. found: what there is, if there is news.
        void Learn(double elapsed, const std::optional<Surroundings>& found);
        /// What the script should find out now, if it is time. heading, metres: to where we walk.
        std::optional<Question> Ask(double heading, double metres, double speed);
        /// The heading to walk in, near to the wanted one. speed: how fast we go, in metres per second.
        double Steer(const Vec3& here, double wanted, double speed);
        /// Whether that is another heading than the wanted one.
        bool Aside() const { return aside; }

    private:
        struct Known { Walker walker; Vec3 velocity; double age = 0; bool fresh = false; };
        double Cost(const Vec3& here, double heading, double speed) const;

        std::map<int, Known> known;
        std::vector<double> free;
        double freeHeading = 0, askedHeading = 0, sinceAsked = 1e9, sinceFound = 0, elapsed = 0;
        double turn = 0, sinceTurn = 1e9; // from the wanted heading, and the last side is kept for a while
        int side = 0;
        double turned = 0, givenUp = 0;   // seconds
        bool aside = false;
    };
}

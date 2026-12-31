#pragma once

#include <map>
#include <optional>
#include <string>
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
        std::optional<Vec3> velocity; // in metres per second, if the game says
    };

    /// What the script finds around us, once every two seconds: looking costs the game time.
    struct Surroundings
    {
        /// Directions in which it tries whether one can walk: so many, so far apart, with the one asked for in the middle.
        static constexpr int Rays = 11;
        static constexpr double Apart = 15;

        std::vector<Walker> walkers;
        /// The part of the way that is free in each direction, from 0 to 1, in quarters. Empty if unknown.
        std::vector<double> free;
        /// The most that looking took in one frame, in milliseconds, and what part of it that was.
        double slowest = 0;
        std::string what;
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
        std::optional<Question> Ask(const Vec3& here, double heading, double metres, double speed);
        /// The heading to walk in, near to the wanted one. speed: how fast we go, in metres per second.
        double Steer(const Vec3& here, double wanted, double speed);
        /// Whether that is another heading than the wanted one.
        bool Aside() const { return aside; }

    private:
        struct Known { Walker walker; Vec3 velocity; double age = 0; bool fresh = false; };
        double Cost(const Vec3& here, double heading, double speed) const;
        bool Blocked(const Vec3& at) const;

        std::map<int, Known> known;
        std::vector<double> free;
        Vec3 freeFrom, askedFrom; // where we were then: we walk on before the next look
        double freeHeading = 0, askedHeading = 0, freeReach = 0, askedReach = 0, careFor = 0;
        double sinceAsked = 1e9, sinceFound = 0, elapsed = 0;
        double turn = 0, sinceTurn = 1e9; // from the wanted heading, and the last side is kept for a while
        int side = 0;
        double turned = 0, givenUp = 0;   // seconds
        bool aside = false, waiting = false; // for an answer
    };
}

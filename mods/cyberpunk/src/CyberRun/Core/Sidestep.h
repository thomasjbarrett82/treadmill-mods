#pragma once

#include <map>
#include <optional>
#include <string>
#include <vector>

#include "Core/Basics.h"

namespace CyberRun
{
    /// Someone near us.
    struct Walker
    {
        std::string id; // the same one as long as they are near
        Vec3 at;
    };

    /// What the script finds ahead of us. It looks in one direction in each frame, as looking costs the game time.
    struct Surroundings
    {
        /// Directions in which it looks: so many, so far apart, with the one asked for in the middle.
        static constexpr int Rays = 11;
        static constexpr double Apart = 15;

        /// The part of the way that is free in each direction, from 0 to 1. Empty if unknown.
        std::vector<double> free;
        /// Where something is, from left to right.
        std::vector<Vec3> hits;
        /// What is in the middle direction, for the log.
        std::string what;
        std::vector<Walker> people;
    };

    /// Turns the autopilot aside in time, to pass people, cars, barriers and so on instead of walking into them. It remembers where
    /// something was for a few seconds, as a car is too wide to be seen whole from beside it.
    class Sidestep
    {
    public:
        struct Question { double heading, reach, range; }; // range: how far to look for people

        void Reset() { *this = {}; }
        /// Every frame. found: what there is, if there is news.
        void Learn(double elapsed, const std::optional<Surroundings>& found);
        /// What the script should find out now, if it is time. heading, metres: to where we walk.
        std::optional<Question> Ask(const Vec3& here, double heading, double metres, double speed);
        /// The heading to walk in, near to the wanted one. speed: how fast we go, in metres per second.
        double Steer(const Vec3& here, double wanted, double speed);
        /// Whether that is another heading than the wanted one.
        bool Aside() const { return aside; }
        /// Whether that is only because of people.
        bool ForPeople() const { return forPeople; }
        size_t People() const { return people.size(); }

    private:
        struct Spot { Vec3 at; double age = 0; };
        struct Known { Vec3 at, velocity; double age = 0; bool fresh = true; };
        /// How bad it is to walk in this direction: 0 if nothing is there, and more the nearer it is.
        double Cost(const Vec3& here, double heading) const;
        /// The same for people, who move: 0 if we do not meet anyone if all go on like this.
        double Crowd(const Vec3& here, double heading, double speed) const;
        /// Whether the last look shows that nothing is there any more.
        bool Gone(const Vec3& at, const Surroundings& seen) const;

        std::vector<Spot> spots;
        std::map<std::string, Known> people;
        Vec3 askedFrom;
        double askedHeading = 0, askedReach = 0, careFor = 1;
        double sinceAsked = 1e9, elapsed = 0;
        double turn = 0, sinceTurn = 1e9; // from the wanted heading, and the last side is kept for a while
        int side = 0;
        double turned = 0, givenUp = 0;   // metres, seconds
        bool aside = false, forPeople = false, waiting = false; // for an answer
    };
}

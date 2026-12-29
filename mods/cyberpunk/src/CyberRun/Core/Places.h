#pragma once

#include <random>
#include <span>

#include "Core/Basics.h"

namespace CyberRun
{
    /// Somewhere to jump to or to wander to. All are on a pavement or a path of the game's.
    struct Place
    {
        std::string_view name, area;
        Vec3 at;

        static std::span<const Place> All();
        /// One that is neither here nor very far away.
        static const Place& Random(const Vec3& here, std::mt19937& random);
    };

    /// Something worth looking at.
    struct Sight
    {
        std::string_view name;
        Vec3 at;
        /// From how far away it is worth a look, in metres.
        double range;
        /// Its size in metres: the view is not blocked by anything this near to the point, as that is the sight itself.
        double radius;
        /// 1 is as likely as an ordinary glance when close by.
        double appeal;

        static std::span<const Sight> All();
    };
}

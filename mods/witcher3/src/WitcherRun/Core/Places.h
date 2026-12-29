#pragma once

#include <random>
#include <span>
#include <vector>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// A signpost or a harbour: somewhere to jump to or to wander to. The game itself says which there are, in the player's
    /// language.
    struct Place
    {
        std::string name;
        Vec3 at;
        double heading = 0; // of someone who arrives there

        /// One that is neither here nor very far away, or null if there is none.
        static const Place* Random(std::span<const Place> places, const Vec3& here, std::mt19937& random);
    };

    /// Something worth looking at.
    struct Sight
    {
        std::string name;
        Vec3 at;
        /// From how far away it is worth a look, in metres.
        double range;
        /// Its size in metres: the view is not blocked by anything this near to the point, as that is the sight itself.
        double radius;
        /// 1 is as likely as an ordinary glance when close by.
        double appeal;

        /// The villages, inns and so on that have a signpost.
        static std::vector<Sight> Of(std::span<const Place> places);
    };
}

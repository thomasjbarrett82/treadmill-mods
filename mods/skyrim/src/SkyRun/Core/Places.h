#pragma once

#include <cstdint>
#include <random>
#include <span>

#include "Core/Basics.h"

namespace SkyRun
{
    /// The outdoor world, by its number in Skyrim.esm. The five big cities are worlds of their own.
    inline constexpr std::uint32_t Tamriel = 0x3C;

    /// Somewhere to start a walk.
    struct Place
    {
        std::string_view area, name;
        std::uint32_t world;
        Vec3 at;

        static std::span<const Place> All();
        /// A random one in this world at a sensible distance, or null if there are none.
        static const Place* Random(std::uint32_t world, const Vec3& here, std::mt19937& random);
    };

    /// Something worth looking at, outdoors in Skyrim.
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

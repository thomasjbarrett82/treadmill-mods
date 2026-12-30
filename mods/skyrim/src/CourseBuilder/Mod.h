#pragma once

#include "Core/Course.h"
#include "Core/Guide.h"
#include "Settings.h"

/// The mod whose courses these are, for the shared part of the course builder.
namespace Mod = SkyRun;
namespace CourseBuilder
{
    using namespace Mod;

    /// Where the autopilot walks if not by the shortest way.
    inline constexpr auto Usual = Mod::WalkOn::Roads;
    /// Of the game's own units, in which courses are saved, to a metre. The builder itself counts in metres.
    inline constexpr double Scale = UnitsPerMetre;
    inline Vec3 Metres(const Vec3& p) { return p * float(1 / Scale); }
    inline Vec3 InUnits(const Vec3& p) { return p * float(Scale); }

    /// The character's speed in metres per second.
    inline double GameMps(double beltMph, const ModSettings& settings)
    {
        PaceSelector pace;
        pace.walkMph = settings.walkMph, pace.jogMph = settings.jogMph, pace.sprintMph = settings.sprintMph;
        pace.Update(beltMph);
        return pace.GameMps();
    }

    /// Skyrim's map as the shared part knows it from the other mods: in metres, and with triangles instead of points.
    class WalkMap
    {
    public:
        static constexpr int None = NavMap::None;
        explicit WalkMap(std::shared_ptr<const NavMap> nav) : nav(std::move(nav)) {}
        Vec3 At(int triangle) const { return Metres(nav->Centre(triangle)); }
        /// Without a height, as for a click on the map: a road if there is one, and otherwise any ground.
        int Nearest(const Vec3& at, double metres, int to = None, bool heightKnown = true) const
        {
            int road = heightKnown ? None : nav->Nearest(InUnits(at), metres, true, to, false);
            return road != None ? road : nav->Nearest(InUnits(at), metres, false, to, heightKnown);
        }
        const std::shared_ptr<const NavMap> nav;
    };

    /// The mod's own way, in metres.
    struct Guide
    {
        struct Plan
        {
            std::vector<Vec3> line;
            std::string problem;
        };
        static Plan Search(const std::shared_ptr<const WalkMap>& map, const Vec3& here, double heading, const Vec3& target, bool heightKnown, bool roads, std::set<int> been, const std::atomic<bool>& cancel)
        {
            auto plan = Mod::Guide::Search(map->nav, InUnits(here), heading, InUnits(target), heightKnown, roads, std::move(been), cancel);
            for (auto& p : plan.line) p = Metres(p);
            return { std::move(plan.line), std::move(plan.problem) };
        }
    };
}

#include "Planner.h"

namespace CourseBuilder
{
    static double Length(const std::vector<Vec3>& line)
    {
        double metres = 0;
        for (size_t i = 1; i < line.size(); i++) metres += (line[i] - line[i - 1]).Flat();
        return metres;
    }

    Leg Leg::Find(const World& world, const Vec3& from, const WayPoint& to, WalkOn walkOn)
    {
        Leg leg;
        if (to.routed)
        {
            auto plan = Guide::Search(world.map, from, 0, to.at, true, walkOn != WalkOn::Direct, {}, false);
            leg.line = std::move(plan.line);
            leg.problem = plan.problem;
            if (leg.line.empty()) leg.line = { from, to.at };
            else leg.warning = world.Routed(leg.line);
            if (double left = (leg.line.back() - to.at).Flat(); leg.problem.empty() && left > to.range)
                leg.problem = std::format("the way ends {:.0f} m from it, and it counts as reached from {:.0f} m", left, to.range);
        }
        else
        {
            Vec3 way = to.at - from;
            int parts = std::max(1, int(std::ceil(way.Flat() / 5)));
            for (int i = 0; i <= parts; i++) leg.line.push_back(from + way * (float(i) / float(parts)));
            leg.warning = world.Straight(leg.line);
        }
        leg.metres = Length(leg.line);
        return leg;
    }

    Profile Profile::Of(const std::vector<Vec3>& line)
    {
        Profile profile;
        if (line.size() < 2) return profile;
        Route route(line);
        profile.metres = route.Remaining();
        if (profile.metres < 1) return profile;

        // Small bumps are not climbing.
        double step = 5;
        int count = int(profile.metres / step) + 1;
        std::vector<double> smooth;
        for (int i = 0; i < count; i++)
        {
            double sum = 0;
            for (int j = -2; j <= 2; j++) sum += route.PointAt(std::clamp((i + j) * step, 0.0, profile.metres)).z;
            smooth.push_back(sum / 5);
            if (i > 0) (smooth[size_t(i)] > smooth[size_t(i) - 1] ? profile.climb : profile.descent) += std::abs(smooth[size_t(i)] - smooth[size_t(i) - 1]);
        }
        for (double at = 0; at + 20 <= profile.metres; at += step)
            if (double slope = (route.PointAt(at + 20).z - route.PointAt(at).z) * 5.0; std::abs(slope) > std::abs(profile.steepest)) profile.steepest = slope;

        int shown = std::clamp(count, 2, MostPoints);
        for (int i = 0; i < shown; i++)
        {
            double metres = profile.metres * i / (shown - 1);
            profile.points.push_back({ metres, route.PointAt(metres) });
        }
        return profile;
    }

    std::optional<Snapped> Snap(const World& world, double x, double y, bool exact, const std::optional<Vec3>& from, std::optional<double> height)
    {
        auto& map = *world.map;
        Vec3 at{ float(x), float(y), 0 };
        int start = from ? map.Nearest(*from, 100) : WalkMap::None;
        int near = map.Nearest(at, 60, start, false);
        bool connected = near != WalkMap::None;
        if (!connected) near = map.Nearest(at, 60, WalkMap::None, false);
        std::optional<Vec3> street;
        if (near != WalkMap::None) street = map.At(near);
        if (street && height)
        {
            auto levels = Levels(map, *street, connected ? from : std::nullopt);
            if (levels.size() > 1) street = *std::ranges::min_element(levels, {}, [&](const Vec3& l) { return std::abs(l.z - *height); });
        }
        if (exact)
        {
            // A bridge is higher than the ground.
            if (street && (*street - at).Flat() < 8) at.z = street->z;
            else if (auto ground = world.Height(at)) at.z = *ground;
            else if (street) at.z = street->z;
            else return std::nullopt;
            return Snapped{ at, connected };
        }
        if (!street) return std::nullopt;
        return Snapped{ *street, connected };
    }

    std::vector<Vec3> Levels(const WalkMap& map, const Vec3& at, const std::optional<Vec3>& from)
    {
        constexpr double Beside = 10, Between = 4; // metres
        int start = from ? map.Nearest(*from, 100) : WalkMap::None;
        std::vector<Vec3> found;
        // Looks from every height, as the nearest one is then what lies there.
        for (float z = -200; z < 1000; z += 2)
            if (int p = map.Nearest({ at.x, at.y, z }, Beside, start); p != WalkMap::None && std::abs(map.At(p).z - z) <= 2) found.push_back(map.At(p));
        std::vector<Vec3> levels;
        for (auto& f : found) // each time a little higher
        {
            if (levels.empty() || f.z - levels.back().z >= Between) levels.push_back(f);
            else if ((f - at).Flat() < (levels.back() - at).Flat()) levels.back() = f;
        }
        return levels;
    }
}

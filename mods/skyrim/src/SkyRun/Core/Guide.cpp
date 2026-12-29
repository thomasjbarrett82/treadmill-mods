#include "Core/Guide.h"

namespace SkyRun
{
    static constexpr double OffRoute = 8, RetryS = 5, AheadMetres = 1000, ExtendAt = 60;

    template <class T>
    static bool Ready(const std::future<T>& f) { return f.valid() && f.wait_for(std::chrono::seconds(0)) == std::future_status::ready; }

    void Guide::CancelSearch()
    {
        if (searchCancel) *searchCancel = true;
        if (searching.valid()) oldSearches.push_back(std::move(searching));
        std::erase_if(oldSearches, [](auto& f) { return Ready(f); });
    }

    void Guide::Reset()
    {
        CancelSearch();
        route.reset();
        goal.reset();
        been.clear();
        planned = false;
        problem.clear();
    }

    void Guide::EnterWorld(const WorldId& w, const std::function<std::vector<std::filesystem::path>()>& files)
    {
        std::erase_if(oldLoads, [](auto& f) { return Ready(f); });
        if (w == world) return;
        Reset();
        if (loadCancel) *loadCancel = true;
        if (loading.valid()) oldLoads.push_back(std::move(loading));
        world = w;
        map = nullptr;
        noMap = w.plugin.empty();
        if (noMap) return;
        log("reading the paths of world " + w.plugin + std::format(" {:06X}", w.number));
        auto cancel = loadCancel = std::make_shared<std::atomic<bool>>(false);
        loading = std::async(std::launch::async, [list = files(), w, cancel]() -> std::shared_ptr<const NavMap> {
            try { return NavMap::Load(list, w, *cancel); }
            catch (const std::bad_alloc&) { return nullptr; }
        });
    }

    Guide::Plan Guide::Search(std::shared_ptr<const NavMap> map, Vec3 here, double heading, std::optional<Vec3> target, bool heightKnown, bool roads, std::set<int> been, const std::atomic<bool>& cancel)
    {
        Plan plan;
        int from = map->Nearest(here, 50, false);
        if (from == NavMap::None) { plan.problem = "no path near you"; return plan; }
        if (target)
        {
            int to = map->Nearest(*target, 100, false, from, heightKnown);
            if (to == NavMap::None) { plan.problem = "no way there on foot"; return plan; }
            plan.way = map->Find(from, to, roads, cancel);
            Vec3 end = *target;
            // Not off the path: a map marker can be on a roof or in a rock.
            if (Vec3 centre = map->Centre(to); !heightKnown || (end - centre).Length() > 5 * UnitsPerMetre) end = centre;
            if (!plan.way.empty()) plan.line = map->Line(plan.way, here, end);
        }
        else
        {
            int road = map->IsRoad(from) ? from : map->Nearest(here, 150, true, from);
            if (road == NavMap::None) { plan.problem = "no road near you"; return plan; }
            plan.way = map->Find(from, road, true, cancel);
            auto rest = map->Ahead(road, heading, AheadMetres, been);
            if (plan.way.empty()) return plan;
            plan.way.insert(plan.way.end(), rest.begin() + 1, rest.end());
            if (plan.way.size() < 2) { plan.problem = "the road ends here"; return plan; }
            plan.line = map->Line(plan.way, here, map->Centre(plan.way.back()));
        }
        if (plan.line.size() < 2) plan.problem = "no way there on foot";
        return plan;
    }

    void Guide::Begin(const Vec3& here, double heading)
    {
        CancelSearch();
        planned = true, again = false;
        sinceSearch.Restart();
        auto cancel = searchCancel = std::make_shared<std::atomic<bool>>(false);
        searching = std::async(std::launch::async, [=, map = map, goal = goal, height = goalHeight, roads = how == WalkOn::Roads, been = been] {
            return Search(map, here, heading, goal, height, roads, been, *cancel);
        });
    }

    std::optional<Vec3> Guide::Next(const Vec3& here, double heading, const std::optional<Vec3>& target, bool heightKnown, WalkOn walkOn, double speed)
    {
        if (Ready(loading))
        {
            map = loading.get();
            noMap = !map;
            log(map ? std::format("paths read: {} triangles", map->Count()) : "no paths here");
        }
        if (noMap) { problem = "no paths are known here"; return std::nullopt; }
        if (!map) { problem = "reading the paths"; return std::nullopt; }

        bool moved = goal.has_value() != target.has_value() || (goal && (*goal - *target).Flat() > UnitsPerMetre) || how != walkOn;
        if (moved)
        {
            Reset();
            goal = target, goalHeight = heightKnown, how = walkOn;
        }
        if (Ready(searching))
        {
            auto plan = searching.get();
            problem = plan.problem;
            if (plan.problem.empty())
            {
                route.emplace(std::move(plan.line));
                if (!goal) been.insert(plan.way.begin(), plan.way.end());
                log(std::format("found a way of {:.0f} m", route->Remaining() / UnitsPerMetre));
            }
            else route.reset(), log("no way: " + plan.problem);
        }
        if (route) route->Update(here);
        bool lost = route && route->OffRoute() > OffRoute * UnitsPerMetre;
        bool ending = route && !goal && route->Remaining() < ExtendAt * UnitsPerMetre;
        if (!searching.valid() && (!planned || again || ((lost || ending || !route) && sinceSearch.Seconds() > (route ? 2 : RetryS))))
        {
            if (lost) log(std::format("{:.0f} m off the way", route->OffRoute() / UnitsPerMetre));
            Begin(here, heading);
        }
        if (!route)
        {
            if (searching.valid()) problem = "finding the way";
            return std::nullopt;
        }
        // Further ahead when faster, so that turns are smooth, but not so far as to cut corners.
        return route->PointAt(route->Progress() + (2 + std::min(speed, 8.0) * 0.4) * UnitsPerMetre);
    }
}

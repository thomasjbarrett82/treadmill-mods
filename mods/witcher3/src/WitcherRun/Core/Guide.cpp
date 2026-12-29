#include "Core/Guide.h"

namespace WitcherRun
{
    static constexpr double OffRouteLimit = 12, RetryS = 5, AheadMetres = 1000, ExtendAt = 60;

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

    void Guide::Forget()
    {
        Reset();
        if (loadCancel) *loadCancel = true;
        if (loading.valid()) oldLoads.push_back(std::move(loading));
        std::erase_if(oldLoads, [](auto& f) { return Ready(f); });
        map.reset();
        asked = noMap = false;
    }

    void Guide::Prepare(std::function<std::shared_ptr<const WalkMap>(const std::atomic<bool>&)> read)
    {
        if (asked) return;
        asked = true;
        log("reading the map");
        auto cancel = loadCancel = std::make_shared<std::atomic<bool>>(false);
        loading = std::async(std::launch::async, [read = std::move(read), cancel]() -> std::shared_ptr<const WalkMap> {
            try { return read(*cancel); }
            catch (const std::exception&) { return nullptr; }
        });
    }

    std::shared_ptr<const WalkMap> Guide::Map()
    {
        if (Ready(loading))
        {
            map = loading.get();
            noMap = !map;
            log(map ? std::format("map read: {} points", map->Count()) : "the map cannot be read");
        }
        return map;
    }

    Guide::Plan Guide::Search(std::shared_ptr<const WalkMap> map, Vec3 here, double heading, std::optional<Vec3> target, bool heightKnown, bool roads, std::set<int> been, const std::atomic<bool>& cancel)
    {
        Plan plan;
        int from = map->Nearest(here, 100);
        if (from == WalkMap::None) { plan.problem = "no road near you"; return plan; }
        if (target)
        {
            int to = map->Nearest(*target, 250, from, heightKnown);
            if (to == WalkMap::None) { plan.problem = "no way there on foot"; return plan; }
            plan.way = map->Find(from, to, roads, cancel);
        }
        else
        {
            plan.way = map->Ahead(from, heading, AheadMetres, been);
            if (plan.way.size() < 2) { plan.problem = "the road ends here"; return plan; }
        }
        if (plan.way.empty()) { plan.problem = "no way there on foot"; return plan; }
        for (int p : plan.way) plan.line.push_back(map->At(p));
        // Not back to the first point if the second is nearer to us than to it.
        if (plan.line.size() > 1 && (plan.line[1] - here).Length() < (plan.line[1] - plan.line[0]).Length()) plan.line.erase(plan.line.begin());
        plan.line.insert(plan.line.begin(), here);
        // All the way there if the road passes right by it.
        if (target && heightKnown && (plan.line.back() - *target).Length() < 5) plan.line.push_back(*target);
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
        Map();
        if (noMap) { problem = "the game's map cannot be read"; return std::nullopt; }
        if (!map) { problem = "reading the map"; return std::nullopt; }

        bool moved = goal.has_value() != target.has_value() || (goal && (*goal - *target).Flat() > 1) || how != walkOn;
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
                log(std::format("found a way of {:.0f} m", route->Remaining()));
            }
            else route.reset(), log("no way: " + plan.problem);
        }
        if (route) route->Update(here);
        bool lost = route && route->OffRoute() > OffRouteLimit;
        bool ending = route && !goal && route->Remaining() < ExtendAt;
        if (!searching.valid() && (!planned || again || ((lost || ending || !route) && sinceSearch.Seconds() > (route ? 2 : RetryS))))
        {
            if (lost) log(std::format("{:.0f} m off the way", route->OffRoute()));
            Begin(here, heading);
        }
        if (!route)
        {
            if (searching.valid()) problem = "finding the way";
            return std::nullopt;
        }
        // Further ahead when faster, so that turns are smooth, but not so far as to cut corners.
        return route->PointAt(route->Progress() + 1.5 + std::min(speed, 8.0) * 0.6);
    }
}

#include "Core/WalkMap.h"

#include <queue>

namespace WitcherRun
{
    static constexpr int TinyIsland = 40; // points: a ledge, which leads nowhere
    static constexpr double Cell = 16;

    static std::uint64_t CellOf(int x, int y) { return std::uint64_t(std::uint32_t(x)) << 32 | std::uint32_t(y); }

    std::shared_ptr<const WalkMap> WalkMap::Build(std::vector<Vec3> at, std::vector<Kind> kindsOf, const std::vector<Edge>& edges)
    {
        auto map = std::make_shared<WalkMap>();
        map->points = std::move(at);
        map->kinds = std::move(kindsOf);
        auto& points = map->points;
        map->Index();

        // Each point's steps together.
        map->first.assign(points.size() + 1, 0);
        for (auto& e : edges) map->first[size_t(e.a) + 1]++, map->first[size_t(e.b) + 1]++;
        for (size_t i = 1; i < map->first.size(); i++) map->first[i] += map->first[i - 1];
        map->steps.resize(edges.size() * 2);
        auto next = map->first;
        for (auto& e : edges)
        {
            float length = float((points[size_t(e.a)] - points[size_t(e.b)]).Length());
            map->steps[next[size_t(e.a)]++] = { e.b, length, e.kind };
            map->steps[next[size_t(e.b)]++] = { e.a, length, e.kind };
        }

        map->island.assign(points.size(), None);
        for (int p = 0; p < map->Count(); p++)
        {
            if (map->island[size_t(p)] != None) continue;
            int number = int(map->size.size());
            std::vector<int> open{ p };
            map->island[size_t(p)] = number;
            for (size_t i = 0; i < open.size(); i++)
                for (auto& s : map->From(open[i]))
                    if (map->island[size_t(s.to)] == None) map->island[size_t(s.to)] = number, open.push_back(s.to);
            map->size.push_back(int(open.size()));
        }
        return map;
    }

    void WalkMap::Index()
    {
        for (int p = 0; p < Count(); p++) grid[CellOf(int(std::floor(At(p).x / Cell)), int(std::floor(At(p).y / Cell)))].push_back(p);
    }

    // --- finding the way -----------------------------------------------------------------

    int WalkMap::Nearest(const Vec3& at, double metres, int to, bool heightKnown) const
    {
        int nearest = None;
        double best = 1e30;
        int cx = int(std::floor(at.x / Cell)), cy = int(std::floor(at.y / Cell)), reach = int(std::ceil(metres / Cell));
        for (int x = cx - reach; x <= cx + reach; x++)
            for (int y = cy - reach; y <= cy + reach; y++)
            {
                auto cell = grid.find(CellOf(x, y));
                if (cell == grid.end()) continue;
                for (int p : cell->second)
                {
                    if (to == None ? Island(p) < TinyIsland : !Connected(p, to)) continue;
                    Vec3 way = At(p) - at;
                    if (way.Flat() > metres) continue;
                    // There are bridges, and caves.
                    double distance = way.Flat() + (heightKnown ? 3 * std::max(0.0, std::abs(double(way.z)) - 1) : 0) + (KindAt(p) == Kind::Ground ? 6 : 0);
                    if (distance < best) best = distance, nearest = p;
                }
            }
        return nearest;
    }

    static double Cost(const WalkMap::Step& step, bool roads)
    {
        using enum WalkMap::Kind;
        return step.length * (step.kind == Road ? 1 : step.kind == Town ? 1.1 : step.kind == Painted ? (roads ? 1.25 : 1) : roads ? 3 : 1.15);
    }

    using Queue = std::priority_queue<std::pair<double, int>, std::vector<std::pair<double, int>>, std::greater<>>;

    std::vector<int> WalkMap::Find(int from, int to, bool roads, const std::atomic<bool>& cancel) const
    {
        if (!Connected(from, to)) return {};
        std::vector<float> cost(points.size(), 1e30f);
        std::vector<int> back(points.size(), None);
        std::vector<bool> done(points.size());
        Queue open;
        open.emplace(0, from);
        cost[size_t(from)] = 0;
        for (int count = 0; !open.empty(); count++)
        {
            if (count % 1024 == 0 && cancel) return {};
            int at = open.top().second;
            open.pop();
            if (at == to)
            {
                std::vector<int> way{ to };
                while (way.back() != from) way.push_back(back[size_t(way.back())]);
                std::ranges::reverse(way);
                return way;
            }
            if (done[size_t(at)]) continue;
            done[size_t(at)] = true;
            for (auto& step : From(at))
            {
                float total = cost[size_t(at)] + float(Cost(step, roads));
                if (total >= cost[size_t(step.to)]) continue;
                cost[size_t(step.to)] = total;
                back[size_t(step.to)] = at;
                open.emplace(total + (At(step.to) - At(to)).Length(), step.to);
            }
        }
        return {};
    }

    std::vector<int> WalkMap::Ahead(int from, double heading, double metres, const std::set<int>& been) const
    {
        // Going back costs more near the start, and so does going where we have been. The first place that is far enough is
        // then the end of the best way.
        constexpr double Back = 20, Been = 4, Behind = -5, Begins = 60;
        Vec3 start = At(from);
        double dx = std::sin(Angle::Rad(heading)), dy = std::cos(Angle::Rad(heading));
        struct Best { double cost, length; int from; bool done; };
        std::unordered_map<int, Best> best{ { from, { 0, 0, from, false } } };
        Queue open;
        open.emplace(0, from);
        int end = from;
        while (!open.empty())
        {
            int at = open.top().second;
            open.pop();
            auto here = best[at];
            if (here.done) continue;
            best[at].done = true;
            if (here.length > best[end].length) end = at;
            if (here.length >= metres) break;
            for (auto& step : From(at))
            {
                Vec3 gone = At(step.to) - start;
                bool back = here.length < Begins && gone.x * dx + gone.y * dy < Behind;
                double total = here.cost + Cost(step, true) * (back ? Back : 1) * (been.contains(step.to) ? Been : 1);
                Best way{ total, here.length + step.length, at, false };
                auto [known, isNew] = best.try_emplace(step.to, way);
                if (!isNew)
                {
                    if (known->second.done || known->second.cost <= total) continue;
                    known->second = way;
                }
                open.emplace(total, step.to);
            }
        }
        std::vector<int> way{ end };
        while (way.back() != from) way.push_back(best[way.back()].from);
        std::ranges::reverse(way);
        return way;
    }

    // --- following it --------------------------------------------------------------------

    Route::Route(std::vector<Vec3> p) : points(std::move(p))
    {
        for (size_t i = 0; i < points.size(); i++) at.push_back(i == 0 ? 0 : at[i - 1] + (points[i] - points[i - 1]).Flat());
    }

    void Route::Update(const Vec3& here)
    {
        double from = progress, to = progress + (started ? 40 : 100), nearest = 1e30, found = progress;
        for (size_t i = 1; i < points.size(); i++)
        {
            if (at[i] < from) continue;
            if (at[i - 1] > to) break;
            Vec3 a = points[i - 1], d = points[i] - a;
            double length = at[i] - at[i - 1];
            double t = length < 0.01 ? 0 : (double(here.x - a.x) * d.x + double(here.y - a.y) * d.y) / (length * length);
            if (length >= 0.01) t = std::max((from - at[i - 1]) / length, std::min((to - at[i - 1]) / length, t));
            t = std::clamp(t, 0.0, 1.0);
            double distance = (a + d * float(t) - here).Flat();
            if (distance < nearest) nearest = distance, found = at[i - 1] + t * length;
        }
        if (nearest == 1e30) nearest = (points.back() - here).Flat();
        progress = found, offRoute = nearest, started = true;
    }

    Vec3 Route::PointAt(double distance) const
    {
        size_t i = size_t(std::ranges::upper_bound(at, distance) - at.begin());
        if (i == 0) return points.front();
        if (i >= points.size()) return points.back();
        return points[i - 1] + (points[i] - points[i - 1]) * float((distance - at[i - 1]) / std::max(at[i] - at[i - 1], 0.01));
    }

    std::vector<Vec3> Route::After(double distance) const
    {
        std::vector<Vec3> result{ PointAt(progress) };
        for (size_t i = 0; i < points.size(); i++)
            if (at[i] > progress && at[i] < progress + distance) result.push_back(points[i]);
        result.push_back(PointAt(progress + distance));
        return result;
    }
}

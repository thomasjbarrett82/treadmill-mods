#include "Core/WalkMap.h"

#include <queue>

namespace CyberRun
{
    static constexpr double Longest = 8;      // metres between points on a lane
    static constexpr double Same = 0.75;      // points this near are one: lanes meet, and many come twice, once for each direction
    static constexpr double LongestLink = 15; // a longer one is not something to walk
    static constexpr double KerbReach = 9;    // from a road to a pavement beside it
    static constexpr int TinyIsland = 40;     // points: a loop on a roof, which leads nowhere
    static constexpr double Cell = 16;
    static constexpr auto Folder = "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.";

    WalkMap::Kind WalkMap::KindOf(std::uint16_t flags)
    {
        if (flags & Highway) return Kind::Highway;
        if (flags & Crossing) return Kind::Crossing;
        if (flags & Pavement) return !(flags & Closed) ? Kind::Pavement : flags & Beside ? Kind::Verge : Kind::Path;
        return flags & (Road | GpsOnly) ? Kind::Road : Kind::Path;
    }

    // --- reading -------------------------------------------------------------------------

    std::vector<WalkMap::Lane> WalkMap::ReadLanes(const Archives& archives)
    {
        auto open = [&](const char* name) { return archives.Read(std::string(Folder) + name); };
        auto kinds = open("traffic_persistent"), lines = open("lane_polygons"), links = open("lane_connections");
        std::vector<Lane> lanes;
        if (!kinds || !lines || !links) return lanes;

        auto resource = Resource::Open(*kinds);
        if (!resource) return lanes;
        auto root = resource->Root();
        resource->Properties(root, [&](std::string_view name, Bytes& data) {
            if (name != "data") return;
            resource->Properties(data, [&](std::string_view part, Bytes& list) {
                if (part != "lanes") return;
                auto count = list.Take<std::uint32_t>();
                if (count > 0x10000) return; // they are numbered in 16 bits
                lanes.resize(count);
                for (auto& lane : lanes)
                    resource->Properties(list, [&](std::string_view field, Bytes& value) { if (field == "flags") lane.flags = value.Take<std::uint16_t>(); });
                if (list.Broken()) lanes.clear();
            });
        });

        // The other two have no named properties to speak of, but plain lists after them.
        auto entries = [&](const std::vector<std::uint8_t>& file, auto read) {
            auto opened = Resource::Open(file);
            if (!opened) return false;
            auto data = opened->Root();
            opened->Properties(data, [](std::string_view, Bytes&) {});
            auto count = data.Take<std::uint32_t>();
            for (std::uint32_t i = 0; i < count && !data.Broken(); i++)
            {
                size_t index = data.Take<std::uint16_t>();
                Lane unused;
                read(data, index < lanes.size() ? lanes[index] : unused);
            }
            return !data.Broken();
        };
        bool good = entries(*lines, [](Bytes& data, Lane& lane) {
            lane.line.clear();
            for (auto n = data.Count(); n > 0 && !data.Broken(); n--)
            {
                float x = data.Take<float>(), y = data.Take<float>(), z = data.Take<float>();
                if (std::isfinite(x) && std::isfinite(y) && std::isfinite(z)) lane.line.push_back({ x, y, z });
            }
            data.Part(size_t(data.Count()) * 8); // its outline
        }) && entries(*links, [&](Bytes& data, Lane& lane) {
            for (auto n = data.Count(); n > 0 && !data.Broken(); n--)
            {
                int to = data.Take<std::uint16_t>();
                data.Take<std::uint16_t>(); // how likely, and whether it is a sharp turn
                float leaves = data.Take<float>(), joins = data.Take<float>();
                if (to < int(lanes.size())) lane.links.push_back({ to, leaves, joins });
            }
            data.Part(size_t(data.Count()) * 2); // which lead here
        });
        if (!good) lanes.clear();
        return lanes;
    }

    std::shared_ptr<const WalkMap> WalkMap::Load(const Archives& archives, const std::atomic<bool>& cancel)
    {
        auto lanes = ReadLanes(archives);
        return cancel || lanes.empty() ? nullptr : Build(lanes);
    }

    // --- building ------------------------------------------------------------------------

    static std::uint64_t CellOf(int x, int y) { return std::uint64_t(std::uint32_t(x)) << 32 | std::uint32_t(y); }

    std::shared_ptr<const WalkMap> WalkMap::Build(const std::vector<Lane>& lanes)
    {
        auto map = std::make_shared<WalkMap>();
        auto& points = map->points;
        auto& kinds = map->kinds;

        // Points that are nearly in the same place become one.
        std::unordered_map<std::uint64_t, std::vector<int>> close;
        auto add = [&](const Vec3& at, Kind kind) {
            int cx = int(std::floor(at.x)), cy = int(std::floor(at.y));
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int y = cy - 1; y <= cy + 1; y++)
                    if (auto cell = close.find(CellOf(x, y)); cell != close.end())
                        for (int p : cell->second)
                            if ((points[size_t(p)] - at).Length() < Same)
                            {
                                kinds[size_t(p)] = std::min(kinds[size_t(p)], kind);
                                return p;
                            }
            points.push_back(at);
            kinds.push_back(kind);
            close[CellOf(cx, cy)].push_back(int(points.size()) - 1);
            return int(points.size()) - 1;
        };

        struct Edge { int a, b; Kind kind; };
        std::vector<Edge> edges;
        auto join = [&](int a, int b, Kind kind) { if (a != b) edges.push_back({ a, b, kind }); };

        // Where each lane's points are along it, to find the place of a link.
        std::vector<std::vector<std::pair<float, int>>> along(lanes.size());
        for (size_t i = 0; i < lanes.size(); i++)
        {
            auto kind = KindOf(lanes[i].flags);
            float gone = 0;
            const Vec3* last = nullptr;
            for (auto& at : lanes[i].line)
            {
                double length = last ? (at - *last).Length() : 0;
                int parts = std::max(1, int(std::ceil(length / Longest)));
                for (int k = last ? 1 : parts; k <= parts; k++)
                {
                    int p = add(last ? *last + (at - *last) * (float(k) / float(parts)) : at, kind);
                    if (!along[i].empty()) join(along[i].back().second, p, kind);
                    along[i].emplace_back(gone + float(length) * float(k) / float(parts), p);
                }
                gone += float(length);
                last = &at;
            }
        }
        auto place = [&](size_t lane, float distance) {
            auto& all = along[lane];
            return all.empty() ? None : std::ranges::min_element(all, {}, [&](auto& p) { return std::abs(p.first - distance); })->second;
        };
        for (size_t i = 0; i < lanes.size(); i++)
            for (auto& link : lanes[i].links)
            {
                int a = place(i, link.leaves), b = place(size_t(link.lane), link.joins);
                if (a != None && b != None && (points[size_t(a)] - points[size_t(b)]).Length() < LongestLink)
                    join(a, b, std::max(KindOf(lanes[i].flags), KindOf(lanes[size_t(link.lane)].flags)));
            }

        // The game joins walking lanes only to walking lanes. Where a footpath ends at a road, one can go on along the road.
        map->Index();
        auto walks = [&](int p) { return kinds[size_t(p)] < Kind::Road; };
        std::vector<int> walkSteps(points.size());
        for (auto& e : edges)
            if (walks(e.a) && walks(e.b)) walkSteps[size_t(e.a)]++, walkSteps[size_t(e.b)]++;
        for (int p = 0; p < map->Count(); p++)
        {
            if (kinds[size_t(p)] != Kind::Road) continue;
            int nearest = None;
            double best = KerbReach;
            const Vec3 at = points[size_t(p)];
            int cx = int(std::floor(at.x / Cell)), cy = int(std::floor(at.y / Cell));
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int y = cy - 1; y <= cy + 1; y++)
                    if (auto cell = map->grid.find(CellOf(x, y)); cell != map->grid.end())
                        for (int q : cell->second)
                        {
                            Vec3 way = points[size_t(q)] - at;
                            if (!walks(q) || std::abs(way.z) > 1) continue;
                            if (double d = way.Length() + (walkSteps[size_t(q)] < 2 ? 0 : 2); d < best) best = d, nearest = q;
                        }
            if (nearest != None) join(p, nearest, Kind::Road);
        }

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
                    // The city has streets above streets.
                    double distance = way.Flat() + (heightKnown ? 3 * std::max(0.0, std::abs(double(way.z)) - 1) : 0) + (KindAt(p) >= Kind::Road ? 12 : KindAt(p) == Kind::Verge ? 6 : 0);
                    if (distance < best) best = distance, nearest = p;
                }
            }
        return nearest;
    }

    static double Cost(const WalkMap::Step& step, bool pavements)
    {
        using enum WalkMap::Kind;
        double times = step.kind == Highway ? (pavements ? 14 : 12) : step.kind == Road ? (pavements ? 6 : 1.5) : step.kind == Verge ? (pavements ? 1.6 : 1.25) : step.kind == Path ? 1.25 : step.kind == Crossing && pavements ? 1.3 : 1;
        return step.length * times;
    }

    using Queue = std::priority_queue<std::pair<double, int>, std::vector<std::pair<double, int>>, std::greater<>>;

    std::vector<int> WalkMap::Find(int from, int to, bool pavements, const std::atomic<bool>& cancel) const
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
                float total = cost[size_t(at)] + float(Cost(step, pavements));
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

#include "Core/WalkMap.h"

#include <charconv>
#include <future>
#include <map>

#include "Core/DrawnMap.h"
#include "Core/Ground.h"

namespace WitcherRun
{
    namespace
    {
        using Kind = WalkMap::Kind;

        /// The net of points of a village, a bridge and so on.
        struct Net
        {
            struct Link { std::uint32_t to; };
            struct Neighbour { int number; std::vector<std::pair<std::uint32_t, std::uint32_t>> pairs; }; // our point, and its point in the same place
            std::vector<Vec3> points;
            std::vector<std::pair<std::uint32_t, std::uint32_t>> links;
            std::vector<Neighbour> neighbours;
            int first = 0;
        };

        /// A file has a net for people and some for larger creatures after it. Links that need a door to be open are left out.
        std::optional<Net> ReadNet(const Bytes& bytes)
        {
            Reader r{ bytes };
            Net net;
            r.Take<std::uint16_t>(), r.Take<std::uint8_t>(), r.Take<std::uint32_t>(); // version, kind and number
            int neighbours = r.Take<std::uint16_t>();
            for (int i = 0; i < neighbours && r.good; i++)
            {
                Net::Neighbour n{ r.Take<std::uint16_t>(), {} };
                r.Take<std::uint32_t>();
                for (int count = r.Take<std::uint16_t>(); count > 0 && r.good; count--)
                {
                    auto ours = r.Take<std::uint32_t>(), its = r.Take<std::uint32_t>();
                    n.pairs.emplace_back(ours, its);
                }
                net.neighbours.push_back(std::move(n));
            }
            r.Take<std::uint32_t>(); // with those behind doors
            auto count = r.Take<std::uint32_t>();
            for (std::uint32_t i = 0; i < count && r.good; i++)
            {
                r.Take<std::uint16_t>();
                float x = r.Take<float>(), y = r.Take<float>(), z = r.Take<float>();
                net.points.push_back({ x, y, z });
                r.Take<std::uint16_t>();
                for (int links = r.Take<std::uint16_t>(); links > 0 && r.good; links--)
                {
                    auto to = r.Take<std::uint32_t>(), door = r.Take<std::uint32_t>();
                    r.Take<std::uint32_t>(); // kind and length
                    if (door == 0xFFFFFFFF && to < count && i < to) net.links.emplace_back(i, to);
                }
            }
            if (!r.good) return std::nullopt;
            return net;
        }

        /// Points by where they are, to find those near.
        class Near
        {
        public:
            explicit Near(double cell) : cell(cell) {}
            void Add(const Vec3& at, int point) { cells[Of(At(at.x), At(at.y))].emplace_back(at, point); }
            /// Calls for each point in the cell of this place and the ones around it.
            template <class T> void Each(const Vec3& at, T&& call) const
            {
                for (int x = At(at.x) - 1; x <= At(at.x) + 1; x++)
                    for (int y = At(at.y) - 1; y <= At(at.y) + 1; y++)
                        if (auto found = cells.find(Of(x, y)); found != cells.end())
                            for (auto& [p, i] : found->second) call(p, i);
            }

        private:
            static std::uint64_t Of(int x, int y) { return std::uint64_t(std::uint32_t(x)) << 32 | std::uint32_t(y); }
            int At(float metres) const { return int(std::floor(metres / cell)); }
            double cell;
            std::unordered_map<std::uint64_t, std::vector<std::pair<Vec3, int>>> cells;
        };

    }

    std::shared_ptr<const WalkMap> WalkMap::Load(const std::filesystem::path& game, const std::string& world, const std::atomic<bool>& cancel)
    {
        auto land = Land::Find(world);
        if (!land) return nullptr;

        // Meanwhile, as both take seconds. Without the drawing there is still the paint.
        auto drawing = std::async(std::launch::async, [&] {
            DrawnMap drawn(game, *land);
            return DrawnRoads(drawn.Tiles(), [&](int x, int y) { return drawn.Tile(x, y); }, land->tiles, land->tile, cancel);
        });
        Ground ground(*land);
        land->EachTile(game, false, cancel, [&](int x, int y, const Bytes& free, const Bytes& height, const Bytes& paint) { ground.Add(x, y, free, height, paint); });
        Bundle runtime(land->Runtime(game), std::string(land->folder) + "navi_cooked\\instance_");
        std::map<int, Net> nets;
        for (auto& name : runtime.Names())
        {
            if (cancel) return nullptr;
            if (!name.ends_with(".navgraph")) continue;
            int number = 0;
            std::from_chars(name.data() + name.rfind("instance_") + 9, name.data() + name.size(), number, 16);
            if (auto net = ReadNet(runtime.Read(name)); net && !net->points.empty()) nets.emplace(number, std::move(*net));
        }
        ground.Take(drawing.get());
        if (cancel || (ground.Side() == 0 && nets.empty())) return nullptr;

        std::vector<Vec3> points;
        std::vector<Kind> kinds;
        std::vector<Edge> edges;
        auto add = [&](const Vec3& at, Kind kind) { points.push_back(at), kinds.push_back(kind); return int(points.size()) - 1; };

        // A net also covers the woods and slopes around a village or a castle. Only what is a road, or is built above the ground, such as
        // a bridge or a paved street, is as good as a street.
        auto street = [&](const Vec3& a, const Vec3& b) {
            constexpr int Parts = 4;
            int open = 0;
            for (int i = 0; i <= Parts; i++)
            {
                Vec3 p = a + (b - a) * (float(i) / float(Parts));
                int x = ground.Index(p.x), y = ground.Index(p.y);
                open += ground.HasTile(x, y) && std::abs(p.z - ground.Height(x, y)) < 0.4 && !ground.Road(x, y);
            }
            return open * 2 <= Parts;
        };

        // The nets, with more points where they are far apart.
        constexpr double Longest = 8;
        Near floor(4), netPoints(8);
        for (auto& [number, net] : nets)
        {
            net.first = int(points.size());
            for (auto& p : net.points) add(p, Kind::Town);
            for (auto [a, b] : net.links)
            {
                int last = net.first + int(a), end = net.first + int(b);
                Vec3 from = points[size_t(last)], way = points[size_t(end)] - from;
                int parts = std::max(1, int(std::ceil(way.Length() / Longest)));
                for (int i = 1; i <= parts; i++)
                {
                    int next = i == parts ? end : add(from + way * (float(i) / float(parts)), Kind::Town);
                    edges.push_back({ last, next, street(points[size_t(last)], points[size_t(next)]) ? Kind::Town : Kind::Ground });
                    last = next;
                }
                int steps = std::max(1, int(std::ceil(way.Length() / 2)));
                for (int i = 0; i <= steps; i++) floor.Add(from + way * (float(i) / float(steps)), 0);
            }
        }
        for (int i = 0; i < int(points.size()); i++) netPoints.Add(points[size_t(i)], i);
        for (auto& [number, net] : nets)
            for (auto& n : net.neighbours)
                if (auto other = nets.find(n.number); other != nets.end() && number < n.number)
                    for (auto [ours, its] : n.pairs)
                        if (ours < net.points.size() && its < other->second.points.size()) edges.push_back({ net.first + int(ours), other->second.first + int(its), Kind::Town });
        if (cancel) return nullptr;

        // The ground. Points in each block with a road, and here and there in the fields.
        constexpr int Sparse = 4, Reach = 2;
        int blocks = ground.Blocks();
        std::vector<int> roadAt(size_t(blocks) * blocks, None), fieldAt(size_t(blocks / Sparse + 1) * (blocks / Sparse + 1), None);
        auto road = [&](int x, int y) { return x < 0 || y < 0 || x >= blocks || y >= blocks ? None : roadAt[size_t(y) * blocks + x]; };
        std::vector<bool> surely; // by point: whether a point on a road is on one that is drawn
        int fields = blocks / Sparse;
        auto field = [&](int x, int y) { return x < 0 || y < 0 || x >= fields || y >= fields ? None : fieldAt[size_t(y) * fields + x]; };
        // The free square nearest to the middle of those that count.
        auto place = [&](int x, int y, auto&& counts, int least) -> std::optional<Vec3> {
            constexpr int B = Ground::Block;
            double sx = 0, sy = 0;
            int count = 0;
            for (int j = y * B; j < y * B + B; j++)
                for (int i = x * B; i < x * B + B; i++)
                    if (counts(i, j)) sx += i, sy += j, count++;
            if (count < least) return std::nullopt;
            sx /= count, sy /= count;
            double best = 1e30;
            int bx = 0, by = 0;
            for (int j = y * B; j < y * B + B; j++)
                for (int i = x * B; i < x * B + B; i++)
                    if (double d = (i - sx) * (i - sx) + (j - sy) * (j - sy); d < best && counts(i, j)) best = d, bx = i, by = j;
            Vec3 at{ float(ground.Place(bx)), float(ground.Place(by)), ground.Height(bx, by) };
            if (ground.At(bx, by) == Ground::Free) return at;
            // In a village the ground may be under a house or a bridge.
            bool good = false;
            floor.Each(at, [&](const Vec3& p, int) { good |= std::abs(p.z - at.z) < 1 && (p - at).Flat() < 5; });
            return good ? std::optional(at) : std::nullopt;
        };
        for (int y = 0; y < blocks; y++)
        {
            if (cancel) return nullptr;
            for (int x = 0; x < blocks; x++)
            {
                if (!ground.HasTile(x * Ground::Block, y * Ground::Block)) continue;
                // On the drawn road if there is one, and not between it and some paint beside it.
                constexpr int Least = Ground::Block * Ground::Block / 5;
                auto at = place(x, y, [&](int i, int j) { return ground.Drawn(i, j) && ground.At(i, j) != Ground::Blocked; }, Least);
                bool sure = at.has_value();
                if (!at)
                {
                    at = place(x, y, [&](int i, int j) { return ground.Painted(i, j) && ground.At(i, j) != Ground::Blocked; }, Least);
                    sure = !ground.HasDrawing(x * Ground::Block, y * Ground::Block);
                }
                if (at) roadAt[size_t(y) * blocks + x] = add(*at, Kind::Road), surely.resize(points.size()), surely.back() = sure;
                if (x % Sparse != Sparse / 2 || y % Sparse != Sparse / 2) continue;
                if (at = place(x, y, [&](int i, int j) { return ground.At(i, j) == Ground::Free; }, Ground::Block * Ground::Block / 4); at) fieldAt[size_t(y / Sparse) * fields + x / Sparse] = add(*at, Kind::Ground);
            }
        }

        // Steeper than this is a cliff, whatever the file says.
        auto join = [&](int a, int b, Kind kind) {
            Vec3 way = points[size_t(b)] - points[size_t(a)];
            if (std::abs(way.z) < 1 + 0.9 * way.Flat() && ground.Clear(points[size_t(a)], points[size_t(b)])) edges.push_back({ a, b, kind });
        };
        for (int y = 0; y < blocks; y++)
        {
            if (cancel) return nullptr;
            for (int x = 0; x < blocks; x++)
                if (int a = road(x, y); a != None)
                    for (int j = 0; j <= Reach; j++)
                        for (int i = j == 0 ? 1 : -Reach; i <= Reach; i++)
                            if (int b = road(x + i, y + j); b != None) join(a, b, surely[size_t(a)] && surely[size_t(b)] ? Kind::Road : Kind::Painted);
        }
        for (int y = 0; y < fields; y++)
        {
            if (cancel) return nullptr;
            for (int x = 0; x < fields; x++)
            {
                int a = field(x, y);
                if (a == None) continue;
                for (auto [i, j] : { std::pair(1, 0), std::pair(-1, 1), std::pair(0, 1), std::pair(1, 1) })
                    if (int b = field(x + i, y + j); b != None) join(a, b, Kind::Ground);
                for (int j = -Sparse / 2 - 1; j <= Sparse / 2 + 1; j++)
                    for (int i = -Sparse / 2 - 1; i <= Sparse / 2 + 1; i++)
                        if (int b = road(x * Sparse + Sparse / 2 + i, y * Sparse + Sparse / 2 + j); b != None) join(a, b, Kind::Ground);
            }
        }

        // Into the villages and onto the bridges.
        for (int p = 0; p < int(points.size()); p++)
            if (kinds[size_t(p)] != Kind::Town)
                netPoints.Each(points[size_t(p)], [&](const Vec3& at, int q) {
                    if (std::abs(at.z - points[size_t(p)].z) < 1.2 && (at - points[size_t(p)]).Flat() < 8) join(p, q, kinds[size_t(p)] == Kind::Road ? Kind::Town : Kind::Ground);
                });
        if (cancel || points.empty()) return nullptr;
        return Build(std::move(points), std::move(kinds), edges);
    }
}

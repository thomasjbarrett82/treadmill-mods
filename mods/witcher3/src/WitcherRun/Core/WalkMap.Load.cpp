#include "Core/WalkMap.h"

#include <charconv>
#include <cstring>
#include <map>

#include "Core/Bundle.h"

namespace WitcherRun
{
    namespace
    {
        using Kind = WalkMap::Kind;

        struct Land
        {
            std::string_view name, folder;
            int tiles;                 // in each direction; the middle of the land is at 0, 0
            double tile;               // metres
            double low, range;         // heights
            std::uint32_t roads;       // the ground textures that are used for roads and paths
        };

        constexpr std::uint32_t Of(std::initializer_list<int> numbers)
        {
            std::uint32_t all = 0;
            for (int n : numbers) all |= 1u << n;
            return all;
        }

        /// Not in the game's files in a form that we can read, so measured: the heights by comparing with the points of the nets,
        /// and the roads by looking at a picture of where each texture is.
        constexpr Land Lands[] = {
            { "prolog_village", "levels\\prolog_village\\", 16, 125, -37, 82, Of({ 2, 4, 8, 11, 14, 15, 18, 19, 26, 27 }) },
            { "prolog_village_winter", "levels\\prolog_village_winter\\", 16, 125, -37, 82, 0 },
            { "novigrad", "levels\\novigrad\\", 46, 187.5, -65, 360, Of({ 4, 7, 8, 14, 15, 16, 17 }) },
            { "skellige", "levels\\skellige\\", 32, 233.5, -77, 384.85, Of({ 3, 18, 19 }) },
            { "kaer_morhen", "levels\\kaer_morhen\\", 16, 500, -118, 1800, Of({ 11, 14, 15, 16 }) },
            { "bob", "dlc\\bob\\data\\levels\\bob\\", 32, 250, -15, 1800, Of({ 3, 9, 10, 20 }) },
            { "wyzima_castle", "levels\\wyzima_castle\\", 9, 400, -49.85, 99.7, 0 },
            { "island_of_mist", "levels\\island_of_mist\\", 4, 466.7, -80, 388, 0 },
            { "the_spiral", "levels\\the_spiral\\", 24, 1000.0 / 3, -100, 700, 0 },
        };

        /// Reads numbers one after the other. good is false once there are not enough.
        struct Reader
        {
            const Bytes& bytes;
            size_t at = 0;
            bool good = true;

            template <class T> T Take()
            {
                T value{};
                if (at + sizeof(T) > bytes.size()) { good = false; return value; }
                std::memcpy(&value, bytes.data() + at, sizeof(T));
                at += sizeof(T);
                return value;
            }
        };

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

        /// The ground of the whole land in small squares.
        class Ground
        {
        public:
            /// Free: one can walk there. Net: part of a village and so on, whose net says more.
            enum Square { Free, Blocked, InNet };
            static constexpr int Block = 8; // squares: about 3 to 4 m

            explicit Ground(const Land& land) : land(land), tiles(size_t(land.tiles) * land.tiles) {}

            void Add(int x, int y, const Bytes& free, const Bytes& height, const Bytes& paint)
            {
                Reader r{ free };
                r.Take<std::uint16_t>();
                int across = r.Take<std::uint16_t>();
                size_t size = size_t(across) * across / 4;
                if (x >= land.tiles || y >= land.tiles || across < 64 || free.size() < 4 + size || height.empty() || (side && side != across)) return;
                side = across;
                auto& t = tiles[size_t(y) * land.tiles + x];
                t.free.assign(free.begin() + 4, free.begin() + 4 + std::ptrdiff_t(size));
                t.height = height;
                t.paint = paint;
                t.heights = int(std::sqrt(double(height.size() / 2)) + 0.5);
                t.paints = int(std::sqrt(double(paint.size() / 2)) + 0.5);
            }

            int Side() const { return side; }
            int Blocks() const { return side / Block * land.tiles; }
            double Metres() const { return land.tile / std::max(side, 1); }
            int Index(double metres) const { return int(std::floor((metres + land.tiles * land.tile / 2) / Metres())); }
            double Place(double index) const { return (index + 0.5) * Metres() - land.tiles * land.tile / 2; }

            bool HasTile(int x, int y) const { return Tile(x, y) != nullptr; }
            Square At(int x, int y) const
            {
                auto t = Tile(x, y);
                if (!t) return Blocked;
                size_t i = size_t(y % side) * side + x % side;
                int value = t->free[i / 4] >> (i % 4 * 2) & 3;
                return value == 0 ? Free : value == 2 ? InNet : Blocked;
            }
            bool Road(int x, int y) const
            {
                auto t = Tile(x, y);
                return t && t->paints && land.roads >> (Number(t->paint, t->paints, x, y) & 31) & 1;
            }
            float Height(int x, int y) const
            {
                auto t = Tile(x, y);
                return t ? float(land.low + Number(t->height, t->heights, x, y) / 65535.0 * land.range) : 0;
            }
            /// Whether one can walk straight from one to the other.
            bool Clear(const Vec3& a, const Vec3& b) const
            {
                int parts = std::max(1, int(std::ceil((b - a).Flat() / Metres())));
                for (int i = 1; i < parts; i++)
                {
                    Vec3 p = a + (b - a) * (float(i) / float(parts));
                    if (At(Index(p.x), Index(p.y)) == Blocked) return false;
                }
                return true;
            }

        private:
            struct Part
            {
                Bytes free, height, paint;
                int heights = 0, paints = 0;
            };
            const Part* Tile(int x, int y) const
            {
                if (side == 0 || x < 0 || y < 0 || x >= side * land.tiles || y >= side * land.tiles) return nullptr;
                auto& t = tiles[size_t(y / side) * land.tiles + x / side];
                return t.free.empty() ? nullptr : &t;
            }
            int Number(const Bytes& of, int across, int x, int y) const
            {
                size_t i = (size_t(y % side) * across / side * across + size_t(x % side) * across / side) * 2;
                return of[i] | of[i + 1] << 8;
            }

            const Land& land;
            std::vector<Part> tiles;
            int side = 0;
        };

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

        /// The two numbers in a name such as terrain_4x12.navtile.
        std::optional<std::pair<int, int>> Numbers(std::string_view name, std::string_view before, std::string_view between)
        {
            size_t a = name.rfind(before), b = name.find(between, a + before.size());
            if (a == name.npos || b == name.npos) return std::nullopt;
            int x = -1, y = -1;
            std::from_chars(name.data() + a + before.size(), name.data() + b, x);
            std::from_chars(name.data() + b + between.size(), name.data() + name.size(), y);
            return x < 0 || y < 0 ? std::nullopt : std::optional(std::pair(x, y));
        }
    }

    std::shared_ptr<const WalkMap> WalkMap::Load(const std::filesystem::path& game, const std::string& world, const std::atomic<bool>& cancel)
    {
        auto land = std::ranges::find(Lands, world, &Land::name);
        if (land == std::end(Lands)) return nullptr;
        auto folder = game / "content" / "content0" / "bundles";
        Bundle runtime(folder / ("world_" + world + "_runtime.bundle"), std::string(land->folder) + "navi_cooked\\");
        Bundle buffers(folder / "buffers.bundle", std::string(land->folder) + "terrain_tiles\\");

        // The ground.
        Ground ground(*land);
        std::map<std::pair<int, int>, std::string> tiles;
        for (auto& name : buffers.Names())
            if (name.ends_with(".w2ter.1.buffer"))
                if (auto n = Numbers(name, "tile_", "_x_")) tiles[{ n->second, n->first }] = name.substr(0, name.size() - 8);
        std::map<int, Net> nets;
        for (auto& name : runtime.Names())
        {
            if (cancel) return nullptr;
            if (name.ends_with(".navtile"))
            {
                auto n = Numbers(name, "terrain_", "x");
                auto tile = n ? tiles.find(*n) : tiles.end();
                if (tile == tiles.end()) continue;
                auto free = runtime.Read(name);
                // Much of a land is sea: nothing is free.
                if (free.size() < 5 || std::all_of(free.begin() + 4, free.end(), [](auto b) { return b == 0x55; })) continue;
                ground.Add(n->first, n->second, free, buffers.Read(tile->second + "1.buffer"), buffers.Read(tile->second + "2.buffer"));
            }
            else if (size_t at = name.rfind("instance_"); at != name.npos && name.ends_with(".navgraph"))
            {
                int number = 0;
                std::from_chars(name.data() + at + 9, name.data() + name.size(), number, 16);
                if (auto net = ReadNet(runtime.Read(name)); net && !net->points.empty()) nets.emplace(number, std::move(*net));
            }
        }
        if (ground.Side() == 0 && nets.empty()) return nullptr;

        std::vector<Vec3> points;
        std::vector<Kind> kinds;
        std::vector<Edge> edges;
        auto add = [&](const Vec3& at, Kind kind) { points.push_back(at), kinds.push_back(kind); return int(points.size()) - 1; };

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
                    edges.push_back({ last, next, Kind::Town });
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
                if (auto at = place(x, y, [&](int i, int j) { return ground.Road(i, j) && ground.At(i, j) != Ground::Blocked; }, Ground::Block * Ground::Block / 5)) roadAt[size_t(y) * blocks + x] = add(*at, Kind::Road);
                if (x % Sparse != Sparse / 2 || y % Sparse != Sparse / 2) continue;
                if (auto at = place(x, y, [&](int i, int j) { return ground.At(i, j) == Ground::Free; }, Ground::Block * Ground::Block / 4)) fieldAt[size_t(y / Sparse) * fields + x / Sparse] = add(*at, Kind::Ground);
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
                            if (int b = road(x + i, y + j); b != None) join(a, b, Kind::Road);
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

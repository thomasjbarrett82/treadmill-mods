#include "Core/NavMap.h"

#include <cstring>
#include <queue>

#include <Windows.h>
#include <zlib.h>

namespace SkyRun
{
    // --- reading the plugins -------------------------------------------------------------

    namespace
    {
        struct Damaged {};

        /// Part of a file. Reading past its end throws.
        struct Bytes
        {
            const std::uint8_t* data = nullptr;
            size_t size = 0;

            Bytes Part(size_t from, size_t count) const
            {
                if (from > size || count > size - from) throw Damaged();
                return { data + from, count };
            }
            template <class T>
            T Get(size_t at) const
            {
                T value;
                std::memcpy(&value, Part(at, sizeof(T)).data, sizeof(T));
                return value;
            }
            bool Is(size_t at, const char (&type)[5]) const { return std::memcmp(Part(at, 4).data, type, 4) == 0; }
        };

        class Mapped
        {
        public:
            explicit Mapped(const std::filesystem::path& path)
            {
                file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
                LARGE_INTEGER length{};
                if (file == INVALID_HANDLE_VALUE || !GetFileSizeEx(file, &length)) return;
                mapping = CreateFileMappingW(file, nullptr, PAGE_READONLY, 0, 0, nullptr);
                if (mapping) view = MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, 0);
                if (view) bytes = { static_cast<const std::uint8_t*>(view), size_t(length.QuadPart) };
            }
            ~Mapped()
            {
                if (view) UnmapViewOfFile(view);
                if (mapping) CloseHandle(mapping);
                if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
            }
            Mapped(const Mapped&) = delete;
            Bytes bytes;

        private:
            HANDLE file, mapping = nullptr;
            void* view = nullptr;
        };

        /// Calls take(type, contents) for each subrecord.
        template <class F>
        void Subrecords(Bytes record, F take)
        {
            std::optional<std::uint32_t> longer; // the size of the next, when it does not fit in 16 bits
            for (size_t at = 0; at + 6 <= record.size;)
            {
                size_t count = longer ? *longer : record.Get<std::uint16_t>(at + 4);
                longer.reset();
                Bytes contents = record.Part(at + 6, count);
                if (record.Is(at, "XXXX")) longer = contents.Get<std::uint32_t>(0);
                else take(record.Part(at, 4), contents);
                at += 6 + count;
            }
        }

        struct Link { std::uint64_t mesh; int triangle; };
        struct RawTriangle { std::uint16_t corners[3]; std::int16_t next[3]; std::uint16_t flags, cover; };
        struct Mesh
        {
            std::vector<Vec3> corners;
            std::vector<RawTriangle> triangles;
            std::vector<Link> links; // triangle -1 = not for walking, such as a drop from a ledge
        };

        class Reader
        {
        public:
            Reader(const WorldId& world, const std::atomic<bool>& cancel) : cancel(cancel), world(Key(Text::Lower(world.plugin), world.number)) {}

            void Read(const std::filesystem::path& path)
            {
                Mapped file(path);
                Bytes all = file.bytes;
                if (all.size < 24 || !all.Is(0, "TES4")) return;
                size_t header = 24 + size_t(all.Get<std::uint32_t>(4));
                owners.clear();
                Subrecords(all.Part(24, header - 24), [&](Bytes type, Bytes text) {
                    if (type.Is(0, "MAST")) owners.push_back(Text::Lower(std::string(reinterpret_cast<const char*>(text.data), strnlen(reinterpret_cast<const char*>(text.data), text.size))));
                });
                owners.push_back(Text::Lower(Text::Utf8(path.filename())));
                for (size_t at = header; at + 24 <= all.size;)
                {
                    size_t count = all.Get<std::uint32_t>(at + 4);
                    if (!all.Is(at, "GRUP") || count < 24) return;
                    if (all.Is(at + 8, "WRLD")) Group(all.Part(at + 24, count - 24));
                    at += count;
                }
            }

            std::unordered_map<std::uint64_t, Mesh> meshes;

        private:
            /// The same for every plugin that means the same record.
            std::uint64_t Key(const std::string& owner, std::uint32_t number)
            {
                auto id = names.try_emplace(owner, names.size()).first->second;
                return std::uint64_t(id) << 32 | (number & 0xFFFFFF);
            }
            std::uint64_t Key(std::uint32_t form) { return Key(owners[std::min(size_t(form >> 24), owners.size() - 1)], form); }

            void Group(Bytes group)
            {
                for (size_t at = 0; at + 24 <= group.size;)
                {
                    size_t count = group.Get<std::uint32_t>(at + 4);
                    if (group.Is(at, "GRUP"))
                    {
                        if (count < 24) throw Damaged();
                        // Type 1 = everything in one world.
                        bool other = group.Get<std::uint32_t>(at + 12) == 1 && Key(group.Get<std::uint32_t>(at + 8)) != world;
                        if (!other) Group(group.Part(at + 24, count - 24));
                        at += count;
                        continue;
                    }
                    if (group.Is(at, "NAVM"))
                    {
                        if (cancel) return;
                        Record(Key(group.Get<std::uint32_t>(at + 12)), group.Get<std::uint32_t>(at + 8), group.Part(at + 24, count));
                    }
                    at += 24 + count;
                }
            }

            void Record(std::uint64_t key, std::uint32_t flags, Bytes contents)
            {
                if (flags & 0x20) { meshes.erase(key); return; } // deleted
                std::vector<std::uint8_t> plain;
                try
                {
                    if (flags & 0x40000)
                    {
                        uLongf size = contents.Get<std::uint32_t>(0);
                        if (size > 64 << 20) return;
                        plain.resize(size);
                        if (uncompress(plain.data(), &size, contents.data + 4, uLong(contents.size - 4)) != Z_OK) return;
                        contents = { plain.data(), size };
                    }
                    Subrecords(contents, [&](Bytes type, Bytes mesh) { if (type.Is(0, "NVNM")) meshes[key] = Parse(mesh); });
                }
                catch (const Damaged&) {} // skip this one
            }

            Mesh Parse(Bytes b)
            {
                Mesh mesh;
                size_t at = 16;
                auto list = [&](size_t each) {
                    size_t count = b.Get<std::uint32_t>(at);
                    if (count > b.size / each) throw Damaged();
                    Bytes part = b.Part(at + 4, count * each);
                    at += 4 + count * each;
                    return part;
                };
                static_assert(sizeof(Vec3) == 12 && sizeof(RawTriangle) == 16);
                Bytes part = list(12);
                mesh.corners.resize(part.size / 12);
                if (part.size) std::memcpy(mesh.corners.data(), part.data, part.size);
                part = list(16);
                mesh.triangles.resize(part.size / 16);
                if (part.size) std::memcpy(mesh.triangles.data(), part.data, part.size);
                part = list(10);
                for (size_t i = 0; i < part.size; i += 10)
                    mesh.links.push_back({ Key(part.Get<std::uint32_t>(i + 4)), part.Get<std::uint32_t>(i) == 0 ? part.Get<std::int16_t>(i + 8) : -1 });
                for (auto& t : mesh.triangles)
                    for (auto c : t.corners)
                        if (c >= mesh.corners.size()) throw Damaged();
                return mesh;
            }

            const std::atomic<bool>& cancel;
            std::unordered_map<std::string, size_t> names;
            std::vector<std::string> owners; // whose records a number in this plugin means, by its first byte
            std::uint64_t world;
        };

        constexpr float CellSize = 1024;
        int Cell(float v) { return int(std::floor(v / CellSize)); }
        std::uint64_t CellKey(int x, int y) { return std::uint64_t(std::uint32_t(x)) << 32 | std::uint32_t(y); }
    }

    std::shared_ptr<const NavMap> NavMap::Load(const std::vector<std::filesystem::path>& plugins, const WorldId& world, const std::atomic<bool>& cancel)
    {
        Reader reader(world, cancel);
        for (auto& plugin : plugins)
        {
            try { reader.Read(plugin); }
            catch (const Damaged&) {} // the rest of this one is lost
            if (cancel) return nullptr;
        }
        auto map = std::make_shared<NavMap>();
        std::unordered_map<std::uint64_t, std::pair<int, int>> first; // of each mesh: its first triangle and how many
        for (auto& [key, mesh] : reader.meshes)
        {
            first[key] = { map->Count(), int(mesh.triangles.size()) };
            auto base = std::uint32_t(map->corners.size());
            map->corners.insert(map->corners.end(), mesh.corners.begin(), mesh.corners.end());
            for (auto& t : mesh.triangles)
                map->triangles.push_back({ { base + t.corners[0], base + t.corners[1], base + t.corners[2] }, { None, None, None }, t.flags });
        }
        for (auto& [key, mesh] : reader.meshes)
        {
            auto [base, count] = first[key];
            for (int i = 0; i < count; i++)
                for (int side = 0; side < 3; side++)
                {
                    int next = mesh.triangles[size_t(i)].next[side];
                    if (next < 0) continue;
                    int& to = map->triangles[size_t(base + i)].next[size_t(side)];
                    if (!(mesh.triangles[size_t(i)].flags >> side & 1)) { if (next < count) to = base + next; continue; }
                    if (next >= int(mesh.links.size())) continue;
                    auto& link = mesh.links[size_t(next)];
                    auto there = first.find(link.mesh);
                    if (there != first.end() && link.triangle >= 0 && link.triangle < there->second.second) to = there->second.first + link.triangle;
                }
        }
        if (map->Count() == 0 || cancel) return nullptr;
        map->Index();
        return map;
    }

    void NavMap::Index()
    {
        island.assign(triangles.size(), None);
        std::vector<int> open;
        for (int i = 0; i < Count(); i++)
        {
            if (island[size_t(i)] != None) continue;
            int number = int(size.size()), count = 0;
            island[size_t(i)] = number;
            for (open.push_back(i); !open.empty(); count++)
            {
                int at = open.back();
                open.pop_back();
                for (int next : At(at).next)
                    if (next != None && island[size_t(next)] == None) island[size_t(next)] = number, open.push_back(next);
            }
            size.push_back(count);
        }
        for (int i = 0; i < Count(); i++)
        {
            auto [x0, x1] = std::minmax({ Corner(i, 0).x, Corner(i, 1).x, Corner(i, 2).x });
            auto [y0, y1] = std::minmax({ Corner(i, 0).y, Corner(i, 1).y, Corner(i, 2).y });
            if (!(x1 - x0 < 1e5f && y1 - y0 < 1e5f)) continue; // makes no sense
            for (int x = Cell(x0); x <= Cell(x1); x++)
                for (int y = Cell(y0); y <= Cell(y1); y++) grid[CellKey(x, y)].push_back(i);
        }
    }

    // --- where is what -------------------------------------------------------------------

    Vec3 NavMap::Centre(int t) const { return (Corner(t, 0) + Corner(t, 1) + Corner(t, 2)) * (1 / 3.f); }

    static double Cross(const Vec3& a, const Vec3& b, const Vec3& c) { return double(b.x - a.x) * (c.y - a.y) - double(b.y - a.y) * (c.x - a.x); }

    /// The point of a triangle nearest to another, seen from above.
    static Vec3 Closest(const Vec3& p, const Vec3& a, const Vec3& b, const Vec3& c)
    {
        double all = Cross(a, b, c), u = Cross(b, c, p), v = Cross(c, a, p), w = Cross(a, b, p);
        if (std::abs(all) > 1e-3 && u / all >= 0 && v / all >= 0 && w / all >= 0)
            return { p.x, p.y, float((u * a.z + v * b.z + w * c.z) / all) };
        Vec3 best = a;
        double nearest = 1e30;
        for (auto [s, e] : { std::pair(a, b), std::pair(b, c), std::pair(c, a) })
        {
            Vec3 d = e - s;
            double length = double(d.x) * d.x + double(d.y) * d.y;
            float t = length < 1e-3 ? 0 : float(std::clamp((double(p.x - s.x) * d.x + double(p.y - s.y) * d.y) / length, 0.0, 1.0));
            Vec3 q = s + d * t;
            if (double flat = (q - p).Flat(); flat < nearest) nearest = flat, best = q;
        }
        return best;
    }

    int NavMap::Nearest(const Vec3& at, double metres, bool road, int to, bool heightKnown) const
    {
        constexpr int TooSmall = 30; // rooftops and the like
        double nearest = metres * UnitsPerMetre;
        int found = None, cx = Cell(at.x), cy = Cell(at.y), rings = int(nearest / CellSize) + 1;
        for (int ring = 0; ring <= rings && (ring - 1) * double(CellSize) < nearest; ring++)
            for (int x = cx - ring; x <= cx + ring; x++)
                for (int y = cy - ring; y <= cy + ring; y += (x == cx - ring || x == cx + ring || ring == 0) ? 1 : 2 * ring)
                {
                    auto cell = grid.find(CellKey(x, y));
                    if (cell == grid.end()) continue;
                    for (int t : cell->second)
                    {
                        if ((road && !IsRoad(t)) || (to == None ? size[size_t(island[size_t(t)])] < TooSmall : !Connected(t, to))) continue;
                        Vec3 d = Closest(at, Corner(t, 0), Corner(t, 1), Corner(t, 2)) - at;
                        double distance = d.Flat() + (heightKnown ? std::abs(d.z) : 0);
                        if (distance < nearest) nearest = distance, found = t;
                    }
                }
        return found;
    }

    // --- finding the way -----------------------------------------------------------------

    using Queue = std::priority_queue<std::pair<double, int>, std::vector<std::pair<double, int>>, std::greater<>>;

    std::vector<int> NavMap::Find(int from, int to, bool roads, const std::atomic<bool>& cancel) const
    {
        // A*: the estimate is never too high, as every cost is at least the distance.
        constexpr double OffRoad = 4, Swim = 3;
        if (!Connected(from, to)) return {};
        struct Best { double cost; int from; bool done; };
        std::unordered_map<int, Best> best{ { from, { 0, from, false } } };
        Queue open;
        Vec3 goal = Centre(to);
        open.emplace((Centre(from) - goal).Length(), from);
        while (!open.empty() && !cancel)
        {
            int at = open.top().second;
            open.pop();
            auto& here = best[at];
            if (here.done) continue;
            here.done = true;
            double cost = here.cost;
            if (at == to)
            {
                std::vector<int> way{ to };
                while (way.back() != from) way.push_back(best[way.back()].from);
                std::ranges::reverse(way);
                return way;
            }
            Vec3 centre = Centre(at);
            for (int next : At(at).next)
            {
                if (next == None) continue;
                Vec3 there = Centre(next);
                double total = cost + (there - centre).Length() * (roads && !IsRoad(next) ? OffRoad : 1) * (At(next).flags & Water ? Swim : 1);
                auto [known, isNew] = best.try_emplace(next, Best{ total, at, false });
                if (!isNew)
                {
                    if (known->second.done || known->second.cost <= total) continue;
                    known->second = { total, at, false };
                }
                open.emplace(total + (there - goal).Length(), next);
            }
        }
        return {};
    }

    std::vector<int> NavMap::Ahead(int from, double heading, double metres, const std::set<int>& been) const
    {
        // Going back costs more near the start, and so does going where we have been. The first place that is far enough is
        // then the end of the best way.
        constexpr double Back = 20, Been = 4;
        double enough = metres * UnitsPerMetre, behind = -5 * UnitsPerMetre, begins = 60 * UnitsPerMetre;
        Vec3 start = Centre(from);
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
            if (here.length >= enough) break;
            Vec3 centre = Centre(at);
            for (int next : At(at).next)
            {
                if (next == None || !IsRoad(next)) continue;
                Vec3 there = Centre(next), gone = there - start;
                double length = (there - centre).Length();
                bool back = here.length < begins && gone.x * dx + gone.y * dy < behind;
                double total = here.cost + length * (back ? Back : 1) * (been.contains(next) ? Been : 1);
                auto [known, isNew] = best.try_emplace(next, Best{ total, here.length + length, at, false });
                if (!isNew)
                {
                    if (known->second.done || known->second.cost <= total) continue;
                    known->second = { total, here.length + length, at, false };
                }
                open.emplace(total, next);
            }
        }
        std::vector<int> way{ end };
        while (way.back() != from) way.push_back(best[way.back()].from);
        std::ranges::reverse(way);
        return way;
    }

    std::vector<Vec3> NavMap::Line(const std::vector<int>& way, const Vec3& from, const Vec3& to) const
    {
        // The sides that are crossed, from the left and the right as one walks.
        struct Gate { Vec3 left, right; };
        std::vector<Gate> gates{ { from, from } };
        for (size_t i = 0; i + 1 < way.size(); i++)
        {
            auto& t = At(way[i]);
            for (int side = 0; side < 3; side++)
            {
                if (t.next[size_t(side)] != way[i + 1]) continue;
                Vec3 a = Corner(way[i], side), b = Corner(way[i], (side + 1) % 3), third = Corner(way[i], (side + 2) % 3);
                if (Cross(a, b, third) < 0) std::swap(a, b);
                // With the triangle on the left of the line from a to b, whoever walks out over it has b on their left.
                double width = (b - a).Flat();
                float in = float(std::min(0.35, 0.6 * UnitsPerMetre / std::max(width, 1.0)));
                gates.push_back({ b + (a - b) * in, a + (b - a) * in });
                break;
            }
        }
        gates.push_back({ to, to });

        // The funnel algorithm: pull a string tight through the gates.
        std::vector<Vec3> line{ from };
        Vec3 apex = from, left = from, right = from;
        size_t leftAt = 0, rightAt = 0;
        auto same = [](const Vec3& a, const Vec3& b) { return (a - b).Flat() < 0.01; };
        for (size_t i = 1; i < gates.size(); i++)
        {
            auto& gate = gates[i];
            if (Cross(apex, right, gate.right) >= 0)
            {
                if (same(apex, right) || Cross(apex, left, gate.right) < 0) right = gate.right, rightAt = i;
                else
                {
                    line.push_back(left);
                    apex = right = left;
                    i = rightAt = leftAt;
                    continue;
                }
            }
            if (Cross(apex, left, gate.left) <= 0)
            {
                if (same(apex, left) || Cross(apex, right, gate.left) > 0) left = gate.left, leftAt = i;
                else
                {
                    line.push_back(right);
                    apex = left = right;
                    i = leftAt = rightAt;
                    continue;
                }
            }
        }
        line.push_back(to);

        // The line knows the height only at its bends. Take it from the gates in between, which hills need.
        std::vector<Vec3> result{ line[0] };
        size_t gate = 1;
        for (size_t i = 1; i < line.size(); i++)
        {
            Vec3 a = line[i - 1], b = line[i];
            for (; gate + 1 < gates.size(); gate++)
            {
                auto& [l, r] = gates[gate];
                double sl = Cross(a, b, l), sr = Cross(a, b, r);
                if (std::abs(sl - sr) < 1e-6) continue;
                double t = std::clamp(sl / (sl - sr), 0.0, 1.0);
                Vec3 crossing = l + (r - l) * float(t);
                Vec3 along = b - a;
                double length = along.Flat(), passed = length < 0.01 ? 0 : (double(crossing.x - a.x) * along.x + double(crossing.y - a.y) * along.y) / length;
                if (passed >= length - 1) { if ((crossing - b).Flat() < 2) gate++; break; } // belongs to the next stretch
                if ((crossing - result.back()).Flat() > UnitsPerMetre) result.push_back(crossing);
            }
            if ((b - result.back()).Flat() > 0.1) result.push_back(b);
        }
        return result;
    }

    // --- following it --------------------------------------------------------------------

    Route::Route(std::vector<Vec3> p) : points(std::move(p))
    {
        for (size_t i = 0; i < points.size(); i++) at.push_back(i == 0 ? 0 : at[i - 1] + (points[i] - points[i - 1]).Flat());
    }

    void Route::Update(const Vec3& here)
    {
        double from = progress, to = progress + (started ? 40 : 100) * UnitsPerMetre, nearest = 1e30, found = progress;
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

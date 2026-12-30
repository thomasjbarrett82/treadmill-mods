#include "Terrain.h"

#include <array>

#include "Core/Places.h"
#include "Core/PluginFile.h"

namespace CourseBuilder
{
    using namespace SkyRun;

    static constexpr float NoGround = -1e9f, NoWater = -1e8f, UsualWater = -14000;
    static constexpr double Between = 128; // units from point to point

    class Terrain::Reader
    {
    public:
        Reader(Terrain& to, const std::atomic<bool>& cancel) : to(to), cancel(cancel) {}

        void Read(const std::filesystem::path& path)
        {
            Mapped file(path);
            Bytes all = file.bytes;
            if (all.size < 24 || !all.Is(0, "TES4")) return;
            owners = Owners(all, path);
            for (size_t at = 24 + size_t(all.Get<std::uint32_t>(4)); at + 24 <= all.size;)
            {
                size_t count = all.Get<std::uint32_t>(at + 4);
                if (!all.Is(at, "GRUP") || count < 24) return;
                if (all.Is(at + 8, "WRLD")) Group(all.Part(at + 24, count - 24));
                at += count;
            }
        }
        bool any = false;

    private:
        void Group(Bytes group)
        {
            for (size_t at = 0; at + 24 <= group.size && !cancel;)
            {
                size_t count = group.Get<std::uint32_t>(at + 4);
                if (group.Is(at, "GRUP"))
                {
                    if (count < 24) throw Damaged();
                    // Type 1 = everything in one world.
                    if (group.Get<std::uint32_t>(at + 12) != 1 || Skyrim(group.Get<std::uint32_t>(at + 8))) Group(group.Part(at + 24, count - 24));
                    at += count;
                    continue;
                }
                bool square = group.Is(at, "CELL");
                if (square || group.Is(at, "LAND"))
                {
                    if (square) cell = -1;
                    auto flags = group.Get<std::uint32_t>(at + 8);
                    try
                    {
                        std::vector<std::uint8_t> plain;
                        Bytes contents = Unpacked(flags, group.Part(at + 24, count), plain);
                        if (!square) Land(contents);
                        else if (!(flags & 0x400)) Cell(contents); // that one is for things which are always loaded
                    }
                    catch (const Damaged&) {} // skip this one
                }
                at += 24 + count;
            }
        }

        bool Skyrim(std::uint32_t form) const { return (form & 0xFFFFFF) == Tamriel && owners[std::min(size_t(form >> 24), owners.size() - 1)] == "skyrim.esm"; }

        void Cell(Bytes contents)
        {
            float level = UsualWater;
            bool wet = false;
            Subrecords(contents, [&](Bytes type, Bytes data) {
                if (type.Is(0, "XCLC"))
                {
                    int x = data.Get<std::int32_t>(0), y = data.Get<std::int32_t>(4);
                    if (x >= -Cells && y >= -Cells && x < Cells && y < Cells) cell = (y + Cells) * Cells * 2 + x + Cells;
                }
                else if (type.Is(0, "XCLW")) { if (float z = data.Get<float>(0); std::abs(z) < 1e6f) level = z; }
                else if (type.Is(0, "DATA")) wet = data.Get<std::uint8_t>(0) & 2;
            });
            if (cell >= 0) to.water[size_t(cell)] = wet ? level : NoWater;
        }

        void Land(Bytes contents)
        {
            if (cell < 0) return;
            Subrecords(contents, [&](Bytes type, Bytes data) {
                if (!type.Is(0, "VHGT")) return;
                float row = data.Get<float>(0);
                Bytes steps = data.Part(4, 33 * 33);
                size_t corner = size_t(cell / (Cells * 2)) * 32 * Side + size_t(cell % (Cells * 2)) * 32;
                for (size_t y = 0; y < 33; y++)
                {
                    row += static_cast<signed char>(steps.data[y * 33]);
                    float z = row;
                    for (size_t x = 0; x < 33; x++)
                    {
                        if (x) z += static_cast<signed char>(steps.data[y * 33 + x]);
                        to.heights[corner + y * Side + x] = std::abs(z) < 1e5f ? z * 8 : NoGround;
                    }
                }
                any = true;
            });
        }

        Terrain& to;
        const std::atomic<bool>& cancel;
        std::vector<std::string> owners;
        int cell = -1; // the last one read, as its land comes next
    };

    std::shared_ptr<const Terrain> Terrain::Load(const std::vector<std::filesystem::path>& plugins, std::shared_ptr<const NavMap> map, const std::atomic<bool>& cancel)
    {
        auto terrain = std::make_shared<Terrain>();
        terrain->heights.assign(size_t(Side) * Side, NoGround);
        terrain->water.assign(size_t(Cells) * Cells * 4, NoWater);
        Reader reader(*terrain, cancel);
        for (auto& plugin : plugins)
        {
            try { reader.Read(plugin); }
            catch (const Damaged&) {} // the rest of this one is lost
            if (cancel) return nullptr;
        }
        if (!reader.any) return nullptr;
        terrain->map = std::move(map);
        terrain->Index();
        return terrain;
    }

    // --- the triangles of the map ----------------------------------------------------------

    /// Calls take(x, y) for every whole point in a triangle. Points from 0 to size - 1.
    template <class F>
    static void Fill(const std::array<Vec3, 3>& t, int size, F take)
    {
        auto [x0, x1] = std::minmax({ t[0].x, t[1].x, t[2].x });
        auto [y0, y1] = std::minmax({ t[0].y, t[1].y, t[2].y });
        if (!(x1 >= 0 && y1 >= 0 && x0 < float(size) && y0 < float(size))) return;
        auto cross = [](const Vec3& a, const Vec3& b, double x, double y) { return (double(b.x) - a.x) * (y - a.y) - (double(b.y) - a.y) * (x - a.x); };
        for (int y = std::max(0, int(std::ceil(y0))); y <= std::min(size - 1, int(std::floor(y1))); y++)
            for (int x = std::max(0, int(std::ceil(x0))); x <= std::min(size - 1, int(std::floor(x1))); x++)
            {
                double u = cross(t[0], t[1], x, y), v = cross(t[1], t[2], x, y), w = cross(t[2], t[0], x, y);
                if ((u >= 0 && v >= 0 && w >= 0) || (u <= 0 && v <= 0 && w <= 0)) take(x, y);
            }
    }

    /// A triangle in points: west and south are the first one, in units, and step is how far apart they are.
    static std::array<Vec3, 3> InPoints(const NavMap& map, int triangle, double west, double south, double step)
    {
        std::array<Vec3, 3> t;
        for (int i = 0; i < 3; i++)
        {
            auto& c = map.Corner(triangle, i);
            t[size_t(i)] = { float((c.x - west) / step), float((c.y - south) / step), 0 };
        }
        return t;
    }

    void Terrain::Index()
    {
        constexpr double Edge = Cells * 4096, Width = Edge * 2 / Tiles;
        walked.assign(heights.size(), 0);
        roadsIn.resize(size_t(Tiles) * Tiles);
        for (int i = 0; i < map->Count(); i++)
        {
            Fill(InPoints(*map, i, -Edge, -Edge, Between), Side, [&](int x, int y) { walked[size_t(y) * Side + size_t(x)] = 1; });
            if (!map->IsRoad(i)) continue;
            roads.push_back(i);
            auto t = InPoints(*map, i, -Edge, -Edge, Width);
            auto [x0, x1] = std::minmax({ t[0].x, t[1].x, t[2].x });
            auto [y0, y1] = std::minmax({ t[0].y, t[1].y, t[2].y });
            if (!(x0 >= 0 && y0 >= 0 && x1 < Tiles && y1 < Tiles)) continue;
            for (int y = int(y0); y <= int(y1); y++)
                for (int x = int(x0); x <= int(x1); x++) roadsIn[size_t(y) * Tiles + size_t(x)].push_back(i);
        }
    }

    // --- pictures --------------------------------------------------------------------------

    std::optional<float> Terrain::Height(double x, double y) const
    {
        double px = x * UnitsPerMetre / Between + Cells * 32, py = y * UnitsPerMetre / Between + Cells * 32;
        if (!(px >= 0 && py >= 0 && px < Side - 1 && py < Side - 1)) return std::nullopt;
        int ix = int(px), iy = int(py);
        double fx = px - ix, fy = py - iy;
        float a = At(ix, iy), b = At(ix + 1, iy), c = At(ix, iy + 1), d = At(ix + 1, iy + 1);
        if (std::min({ a, b, c, d }) == NoGround) return std::nullopt;
        return float(((a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy) / UnitsPerMetre);
    }

    static float Mix(float a, float b, double t) { return a + (b - a) * float(std::clamp(t, 0.0, 1.0)); }

    Terrain::Colour Terrain::Ground(double px, double py) const
    {
        int ix = std::clamp(int(px), 1, Side - 3), iy = std::clamp(int(py), 1, Side - 3);
        double fx = std::clamp(px - ix, 0.0, 1.0), fy = std::clamp(py - iy, 0.0, 1.0);
        // Everything between the four points around it.
        double z = 0, east = 0, north = 0, walk = 0;
        for (int dy = 0; dy < 2; dy++)
            for (int dx = 0; dx < 2; dx++)
            {
                int x = ix + dx, y = iy + dy;
                double part = (dx ? fx : 1 - fx) * (dy ? fy : 1 - fy);
                float here = At(x, y), w = At(x - 1, y), e = At(x + 1, y), s = At(x, y - 1), n = At(x, y + 1);
                if (std::min({ here, w, e, s, n }) == NoGround) return { 24, 28, 30 };
                z += here * part, east += (e - w) * part / (2 * Between), north += (n - s) * part / (2 * Between);
                walk += walked[size_t(y) * Side + size_t(x)] * part;
            }
        int cx = std::clamp(int(px) / 32, 0, Cells * 2 - 1), cy = std::clamp(int(py) / 32, 0, Cells * 2 - 1);
        float level = water[size_t(cy) * Cells * 2 + size_t(cx)];
        if (z < level)
        {
            double deep = (level - z) / 1500;
            return { Mix(92, 48, deep), Mix(126, 78, deep), Mix(143, 101, deep) };
        }
        // Green in the valleys, bare further up, and white on the mountains. The light comes from the north-west.
        double up = (z + 8000) / 16000, snow = (z - 8000) / 14000;
        double light = std::clamp(0.78 + (east - north) * 0.4, 0.35, 1.25) * (0.8 + 0.2 * walk);
        auto shade = [&](float low, float high, float top) { return std::clamp(Mix(Mix(low, high, up), top, snow) * float(light), 0.f, 255.f); };
        return { shade(128, 160, 222), shade(143, 150, 228), shade(101, 124, 234) };
    }

    Image Terrain::Draw(double west, double south, double step, int pixels, const std::vector<int>& triangles) const
    {
        constexpr double Edge = Cells * 4096;
        Image image{ pixels, pixels, std::string(size_t(pixels) * size_t(pixels) * 3, '\0') };
        auto put = [&](int x, int y, const Colour& c) { // y from the south
            char* at = &image.rgb[(size_t(pixels - 1 - y) * size_t(pixels) + size_t(x)) * 3];
            at[0] = char(int(c.r)), at[1] = char(int(c.g)), at[2] = char(int(c.b));
        };
        for (int y = 0; y < pixels; y++)
            for (int x = 0; x < pixels; x++) put(x, y, Ground((west + Edge + x * step) / Between, (south + Edge + y * step) / Between));
        for (int i : triangles) Fill(InPoints(*map, i, west, south, step), pixels, [&](int x, int y) { put(x, y, { 233, 214, 165 }); });
        return image;
    }

    Image Terrain::Picture() const
    {
        constexpr int Pixels = Side - 1;
        return Draw(-Cells * 4096.0 + Between / 2, -Cells * 4096.0 + Between / 2, Between, Pixels, roads);
    }

    Image Terrain::Tile(int x, int y, int pixels) const
    {
        constexpr double Width = Cells * 4096 * 2.0 / Tiles;
        double step = Width / pixels;
        return Draw(x * Width - Cells * 4096 + step / 2, y * Width - Cells * 4096 + step / 2, step, pixels, roadsIn[size_t(y) * Tiles + size_t(x)]);
    }
}

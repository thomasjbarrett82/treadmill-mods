#include "City.h"

#include <execution>
#include <map>
#include <numeric>

namespace CyberRun
{
    using CourseBuilder::Image;
    static constexpr double TileSide = City::Reach * 2 / City::Tiles;
    static constexpr auto Folder3d = "base\\entities\\cameras\\3dmap\\";

    static Vec3 Cross(const Vec3& a, const Vec3& b) { return { a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x }; }
    static float Dot(const Vec3& a, const Vec3& b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
    static Vec3 Unit(const Vec3& a) { auto l = a.Length(); return l > 0 ? a * float(1 / l) : Vec3{ 0, 0, 1 }; }

    // --- reading the models ---------------------------------------------------------------

    /// Calls each with the name and the value of every property of an object within another.
    template <class F>
    static void Each(const Resource& file, Bytes value, F each) { file.Properties(value, each); }

    /// The numbers with the names X, Y, Z and W.
    static std::array<float, 4> Numbers(const Resource& file, Bytes value)
    {
        std::array<float, 4> all{};
        Each(file, value, [&](std::string_view name, Bytes& v) {
            auto at = name.size() == 1 ? std::string_view("XYZW").find(name[0]) : std::string_view::npos;
            if (at != std::string_view::npos) all[at] = v.Take<float>();
        });
        for (float& f : all) if (!std::isfinite(f) || std::abs(f) > 1e5f) f = 0;
        return all;
    }

    City::Model City::Model::Read(const std::vector<std::vector<std::uint8_t>>& file)
    {
        Model model;
        auto resource = file.empty() ? std::nullopt : Resource::Open(file[0]);
        if (!resource) return model;
        struct Part { std::uint32_t corners = 0, numbers = 0, cornersAt = 0, numbersAt = 0; };
        for (auto& object : resource->Objects())
        {
            if (object.type != "rendRenderMeshBlob") continue;
            std::vector<Part> parts;
            std::array<float, 4> scale{}, offset{};
            std::uint32_t numbersAt = 0;
            size_t buffer = 0;
            Each(*resource, Bytes(object.data), [&](std::string_view name, Bytes& value) {
                if (name == "renderBuffer") buffer = value.Take<std::uint32_t>() & 0x7FFFFFFF;
                if (name != "header") return;
                Each(*resource, value, [&](std::string_view field, Bytes& v) {
                    if (field == "quantizationScale") scale = Numbers(*resource, v);
                    if (field == "quantizationOffset") offset = Numbers(*resource, v);
                    if (field == "indexBufferOffset") numbersAt = v.Take<std::uint32_t>();
                    if (field != "renderChunkInfos") return;
                    for (auto n = v.Take<std::uint32_t>(); n > 0 && !v.Broken(); n--)
                    {
                        auto& part = parts.emplace_back();
                        resource->Properties(v, [&](std::string_view what, Bytes& w) {
                            if (what == "numVertices") part.corners = w.Take<std::uint16_t>();
                            if (what == "numIndices") part.numbers = w.Take<std::uint32_t>();
                            if (what == "chunkVertices") Each(*resource, w, [&](std::string_view f, Bytes& o) { if (f == "byteOffsets") o.Take<std::uint32_t>(), part.cornersAt = o.Take<std::uint32_t>(); });
                            if (what == "chunkIndices") Each(*resource, w, [&](std::string_view f, Bytes& o) { if (f == "teOffset") part.numbersAt = o.Take<std::uint32_t>(); });
                        });
                    }
                });
            });
            if (buffer == 0 || buffer >= file.size()) continue;
            for (auto& part : parts)
            {
                Bytes data(file[buffer]);
                auto first = std::uint32_t(model.corners.size());
                data.Go(part.cornersAt);
                for (std::uint32_t i = 0; i < part.corners && !data.Broken(); i++)
                {
                    float p[3];
                    for (int k = 0; k < 3; k++) p[k] = data.Take<std::int16_t>() / 32767.f * scale[size_t(k)] + offset[size_t(k)];
                    data.Take<std::int16_t>();
                    model.corners.push_back({ p[0], p[1], p[2] });
                }
                data.Go(size_t(numbersAt) + part.numbersAt);
                for (std::uint32_t i = 0; i + 2 < part.numbers && !data.Broken(); i += 3)
                {
                    std::array<std::uint32_t, 3> side;
                    for (auto& s : side) s = first + data.Take<std::uint16_t>();
                    if (!data.Broken() && std::ranges::max(side) < model.corners.size()) model.sides.push_back(side);
                }
            }
        }
        return model;
    }

    // Measured in game version 2.51: at is from the entity 3dmap_view.ent, the rest from the materials of 3dmap_triangle_soup.mesh.
    static constexpr City::District Districts[] = {
        { "watson", { -1979.37f, 1873.95f, 0 }, { -1254.47f, -1258.68f, -24.70f }, { 1988.54f, 2032.52f, 475.27f }, 237.175f },
        { "westbrook", { -97.21f, 590.85f, 0 }, { -1078.95f, -1148.69f, -18.42f }, { 1155.12f, 1562.88f, 507.89f }, 197 },
        { "city_center", { -2116.64f, 106.51f, 0 }, { -770.61f, -530.55f, -40.66f }, { 1316.82f, 649.76f, 642.89f }, 168.29f },
        { "heywood", { -1576.73f, -1002.81f, 0 }, { -1080.35f, -418.15f, -38.40f }, { 1136.95f, 1372.16f, 374.18f }, 197.237f },
        { "santo_domingo", { -15.94f, -1610.08f, 0 }, { -1328.95f, -1880.03f, -37.60f }, { 1555.26f, 1369.01f, 332.35f }, 139.342f },
        { "pacifica", { -2422.44f, -2368.16f, 0 }, { -4008.40f, -4575.15f, -51.95f }, { 8258.32f, 7254.10f, 264.31f }, 305.6f },
        { "ep1_dogtown", { 0, 0, 0 }, { -2650, -3126.61f, -0.75f }, { -1025.52f, -1803.58f, 493.58f }, 198.021f },
        { "ep1_spaceport", { -4200, 200, 0 }, { -1168.59f, -765.10f, -41.46f }, { 1219.45f, 1018.70f, 296.50f }, 115.298f },
    };
    std::span<const City::District> City::District::All() { return Districts; }

    std::vector<City::Box> City::District::Read(const std::vector<std::vector<std::uint8_t>>& file) const
    {
        std::vector<Box> all;
        auto resource = file.size() < 2 ? std::nullopt : Resource::Open(file[0]);
        if (!resource) return all;
        size_t width = 0, height = 0;
        Each(*resource, resource->Root(), [&](std::string_view name, Bytes& value) {
            if (name == "width") width = value.Take<std::uint32_t>();
            if (name == "height") height = value.Take<std::uint32_t>();
        });
        // Three squares side by side, with four numbers of 16 bits for each point: the middle, the rotation and the size.
        size_t across = width / 3;
        if (width > 4096 || height > 4096 || file[1].size() < width * height * 8) return all;
        auto point = [&](size_t x, size_t y) {
            std::uint16_t n[4];
            std::memcpy(n, file[1].data() + (y * width + x) * 8, sizeof n);
            return std::array{ n[0] / 65535.f, n[1] / 65535.f, n[2] / 65535.f, n[3] / 65535.f };
        };
        for (size_t y = 0; y < height; y++)
            for (size_t x = 0; x < across; x++)
            {
                auto p = point(x, y), r = point(x + across, y), s = point(x + across * 2, y);
                Vec3 half{ s[0] * largest, s[1] * largest, s[2] * largest };
                if (std::min({ half.x, half.y, half.z }) < 0.05f) continue; // not used
                Vec3 q{ r[0] * 2 - 1, r[1] * 2 - 1, r[2] * 2 - 1 };
                float w = r[3] * 2 - 1, length = std::sqrt(Dot(q, q) + w * w);
                if (length < 0.5f) continue;
                q = q * (1 / length), w /= length;
                auto rotate = [&](const Vec3& v) { Vec3 t = Cross(q, v) * 2; return Unit(v + t * w + Cross(q, t)); };
                all.push_back({ at + low + Vec3{ p[0] * (high.x - low.x), p[1] * (high.y - low.y), p[2] * (high.z - low.z) }, half, { rotate({ 1, 0, 0 }), rotate({ 0, 1, 0 }), rotate({ 0, 0, 1 }) } });
            }
        return all;
    }

    bool City::Box::Has(const Vec3& at) const
    {
        Vec3 d = at - middle;
        return std::abs(Dot(d, axes[0])) < half.x && std::abs(Dot(d, axes[1])) < half.y && std::abs(Dot(d, axes[2])) < half.z;
    }

    // --- putting them together -------------------------------------------------------------

    /// How bright a surface is that faces this way. The sun is in the north-west, as on most maps.
    static float Light(const Vec3& up)
    {
        static const Vec3 sun = Unit({ -0.5f, 0.6f, 1.1f });
        return std::max(0.f, Dot(up, sun));
    }

    void City::Add(Model model, Kind kind, bool turned, const Vec3& at)
    {
        for (auto& c : model.corners) c = (turned ? Vec3{ -c.x, -c.y, c.z } : c) + at;
        // The same place has several corners where pieces of a model meet. The light is that of all sides there.
        std::map<std::array<float, 3>, Vec3> facing;
        auto key = [&](std::uint32_t c) { auto& p = model.corners[c]; return std::array{ p.x, p.y, p.z }; };
        for (auto& s : model.sides)
        {
            Vec3 up = Cross(model.corners[s[1]] - model.corners[s[0]], model.corners[s[2]] - model.corners[s[0]]);
            if (up.z < 0) up = up * -1;
            for (auto c : s) { auto& f = facing[key(c)]; f = f + up; }
        }
        auto first = std::uint32_t(corners.size());
        for (std::uint32_t c = 0; c < model.corners.size(); c++)
        {
            auto f = facing.find(key(c));
            corners.push_back({ model.corners[c], f == facing.end() ? 1 : Light(Unit(f->second)) });
        }
        for (auto& s : model.sides) sides.push_back({ { first + s[0], first + s[1], first + s[2] }, kind });
    }

    void City::Add(const Box& box)
    {
        boxes.push_back(box);
        float half[]{ box.half.x, box.half.y, box.half.z };
        for (size_t k = 0; k < 3; k++)
            for (float way : { -1.f, 1.f })
            {
                // Only what one can see from above.
                Vec3 up = box.axes[k] * way, a = box.axes[(k + 1) % 3] * half[(k + 1) % 3], b = box.axes[(k + 2) % 3] * half[(k + 2) % 3];
                if (up.z < 0.02f) continue;
                Vec3 middle = box.middle + up * half[k];
                auto first = std::uint32_t(corners.size());
                for (auto& c : { middle + a + b, middle + a - b, middle - a - b, middle - a + b }) corners.push_back({ c, Light(up) });
                sides.push_back({ { first, first + 1, first + 2 }, Kind::Building });
                sides.push_back({ { first, first + 2, first + 3 }, Kind::Building });
            }
    }

    static int TileOf(double metres) { return std::clamp(int(std::floor((metres + City::Reach) / TileSide)), 0, City::Tiles - 1); }
    template <class F>
    static void InTiles(std::initializer_list<Vec3> points, double more, F each)
    {
        auto [x0, x1] = std::ranges::minmax(points, {}, &Vec3::x);
        auto [y0, y1] = std::ranges::minmax(points, {}, &Vec3::y);
        for (int y = TileOf(y0.y - more); y <= TileOf(y1.y + more); y++)
            for (int x = TileOf(x0.x - more); x <= TileOf(x1.x + more); x++) each(size_t(y) * City::Tiles + x);
    }

    void City::Index()
    {
        sidesIn.resize(size_t(Tiles) * Tiles), boxesIn.resize(sidesIn.size()), stepsIn.resize(sidesIn.size()), lanesIn.resize(sidesIn.size());
        for (std::uint32_t i = 0; i < sides.size(); i++)
        {
            auto& c = sides[i].corners;
            InTiles({ corners[c[0]].at, corners[c[1]].at, corners[c[2]].at }, 0, [&](size_t t) { sidesIn[t].push_back(i); });
        }
        for (std::uint32_t i = 0; i < boxes.size(); i++)
        {
            float reach = float(boxes[i].half.Length());
            InTiles({ boxes[i].middle }, reach, [&](size_t t) { boxesIn[t].push_back(i); });
        }
        for (int p = 0; map && p < map->Count(); p++)
            for (auto& step : map->From(p))
            {
                bool walk = step.kind < WalkMap::Kind::Road, drive = std::min(map->KindAt(p), map->KindAt(step.to)) >= WalkMap::Kind::Road;
                if (step.to > p && (walk || drive)) InTiles({ map->At(p), map->At(step.to) }, 3, [&](size_t t) { (walk ? stepsIn : lanesIn)[t].emplace_back(p, step.to); });
            }
    }

    std::shared_ptr<const City> City::Load(const Archives& archives, std::shared_ptr<const WalkMap> map, const std::atomic<bool>& cancel)
    {
        auto city = std::make_shared<City>();
        city->map = std::move(map);
        auto read = [&](const char* name) { return cancel ? Model() : Model::Read(archives.ReadAll(std::string(Folder3d) + name + ".mesh")); };
        city->Add(read("3dmap_terrain"), Kind::Ground);
        if (city->sides.empty()) return nullptr;
        // As that entity places them.
        city->Add(read("3dmap_cliffs"), Kind::Ground, false, { -2255, -3050, 0 });
        city->Add(read("3dmap_water"), Kind::Water, false, { 0, 0, -2 });
        city->Add(read("3dmap_roads"), Kind::Road, true);
        for (auto& district : District::All())
            for (auto& box : cancel ? std::vector<Box>() : district.Read(archives.ReadAll(std::format("base\\fx\\textures\\3dmap\\static\\{}_data.xbm", district.name)))) city->Add(box);
        if (cancel) return nullptr;
        city->Index();
        return city;
    }

    // --- drawing --------------------------------------------------------------------------

    using Colour = std::array<float, 3>;
    static Colour Mix(const Colour& a, const Colour& b, float part) { return { a[0] + (b[0] - a[0]) * part, a[1] + (b[1] - a[1]) * part, a[2] + (b[2] - a[2]) * part }; }

    static constexpr Colour Street{ 98, 101, 108 };

    Image City::Tile(int tx, int ty, int pixels) const
    {
        constexpr int Finer = 2; // drawn so many times larger, for smooth edges
        int size = pixels * Finer;
        double west = tx * TileSide - Reach, north = (ty + 1) * TileSide - Reach, scale = size / TileSide;
        struct Dot { float z = -1e9f, light = 0; Kind kind = Kind::None; };
        std::vector<Dot> dots(size_t(size) * size);
        size_t tile = size_t(ty) * Tiles + tx;

        for (auto i : sidesIn[tile])
        {
            auto& side = sides[i];
            const Corner* c[]{ &corners[side.corners[0]], &corners[side.corners[1]], &corners[side.corners[2]] };
            double x[3], y[3];
            for (int k = 0; k < 3; k++) x[k] = (c[k]->at.x - west) * scale - 0.5, y[k] = (north - c[k]->at.y) * scale - 0.5;
            double area = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0]);
            if (std::abs(area) < 1e-9) continue;
            // The roads lie in the ground, which is rougher.
            float above = side.kind == Kind::Road ? 4.f : 0.f;
            auto [x0, x1] = std::ranges::minmax(x);
            auto [y0, y1] = std::ranges::minmax(y);
            for (int py = std::max(0, int(std::ceil(y0))); py <= std::min(size - 1, int(std::floor(y1))); py++)
                for (int px = std::max(0, int(std::ceil(x0))); px <= std::min(size - 1, int(std::floor(x1))); px++)
                {
                    double b = ((px - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (py - y[0])) / area, d = ((x[1] - x[0]) * (py - y[0]) - (px - x[0]) * (y[1] - y[0])) / area, a = 1 - b - d;
                    if (a < -1e-9 || b < -1e-9 || d < -1e-9) continue;
                    float z = float(a * c[0]->at.z + b * c[1]->at.z + d * c[2]->at.z) + above;
                    auto& dot = dots[size_t(py) * size + px];
                    if (z > dot.z) dot = { z, float(a * c[0]->light + b * c[1]->light + d * c[2]->light), side.kind };
                }
        }

        std::vector<Colour> colours(dots.size());
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                size_t i = size_t(y) * size + x;
                auto& d = dots[i];
                Colour c{ 58, 84, 104 }; // water, and beyond the edge
                if (d.kind == Kind::Ground) c = Mix({ 150, 142, 122 }, { 190, 172, 138 }, std::clamp(d.z / 250, 0.f, 1.f));
                if (d.kind == Kind::Road) c = Street;
                if (d.kind == Kind::Building) c = Mix({ 122, 134, 152 }, { 188, 200, 216 }, std::clamp(d.z / 220, 0.f, 1.f));
                if (d.kind != Kind::None && d.kind != Kind::Water)
                {
                    float light = d.kind == Kind::Road ? 1 : 0.45f + 0.65f * d.light;
                    // The edge of a roof.
                    if (d.kind == Kind::Building)
                        for (size_t other : { x > 0 ? i - 1 : i, y > 0 ? i - size : i, x + 1 < size ? i + 1 : i, y + 1 < size ? i + size : i })
                            if (d.z - dots[other].z > 2.5f) { light *= 0.72f; break; }
                    for (auto& k : c) k *= light;
                }
                colours[i] = c;
            }

        // How much of each point the lines between places of the map cover. metres: how wide they are. hidden: what is left of them where
        // they go under something.
        auto lines = [&](const std::vector<std::pair<int, int>>& steps, double metres, float hidden) {
            double half = std::max(metres / 2 * scale, 0.5);
            std::vector<float> covered(dots.size());
            for (auto [p, q] : steps)
            {
                auto& a = map->At(p);
                auto& b = map->At(q);
                double ax = (a.x - west) * scale - 0.5, ay = (north - a.y) * scale - 0.5, dx = (b.x - a.x) * scale, dy = (a.y - b.y) * scale;
                auto within = [&](double v) { return std::clamp(int(v), 0, size - 1); };
                for (int y = within(ay + std::min(0.0, dy) - half - 1); y <= within(ay + std::max(0.0, dy) + half + 1); y++)
                    for (int x = within(ax + std::min(0.0, dx) - half - 1); x <= within(ax + std::max(0.0, dx) + half + 1); x++)
                    {
                        double t = std::clamp(((x - ax) * dx + (y - ay) * dy) / std::max(dx * dx + dy * dy, 1e-9), 0.0, 1.0);
                        float part = float(std::clamp(half + 0.5 - std::hypot(ax + dx * t - x, ay + dy * t - y), 0.0, 1.0));
                        size_t i = size_t(y) * size + x;
                        // The ground is only roughly known, so it hides nothing.
                        if ((dots[i].kind == Kind::Road || dots[i].kind == Kind::Building) && dots[i].z > a.z + (b.z - a.z) * t + 6) part *= hidden;
                        covered[i] = std::max(covered[i], part);
                    }
            }
            return covered;
        };
        auto drive = lines(lanesIn[tile], 4.5, 0.3f), walk = lines(stepsIn[tile], 1.8, 0.6f);
        for (size_t i = 0; i < colours.size(); i++) colours[i] = Mix(colours[i], Street, drive[i]);

        Image image{ pixels, pixels, std::string(size_t(pixels) * pixels * 3, '\0') };
        for (int y = 0; y < pixels; y++)
            for (int x = 0; x < pixels; x++)
                for (size_t k = 0; k < 3; k++)
                {
                    static constexpr Colour Pavement{ 244, 226, 160 };
                    float sum = 0;
                    for (int j = 0; j < Finer * Finer; j++)
                    {
                        size_t i = size_t(y * Finer + j / Finer) * size + x * Finer + j % Finer;
                        sum += colours[i][k] + (Pavement[k] - colours[i][k]) * walk[i] * 0.9f;
                    }
                    image.rgb[(size_t(y) * pixels + x) * 3 + k] = char(std::clamp(sum / (Finer * Finer), 0.f, 255.f));
                }
        return image;
    }

    Image City::Picture(int pixels) const
    {
        int across = Tiles * pixels;
        Image image{ across, across, std::string(size_t(across) * across * 3, '\0') };
        std::vector<int> all(size_t(Tiles) * Tiles);
        std::iota(all.begin(), all.end(), 0);
        std::for_each(std::execution::par, all.begin(), all.end(), [&](int t) {
            auto part = Tile(t % Tiles, t / Tiles, pixels);
            for (int y = 0; y < pixels; y++)
                std::memcpy(image.rgb.data() + ((size_t(Tiles - 1 - t / Tiles) * pixels + y) * across + size_t(t % Tiles) * pixels) * 3, part.rgb.data() + size_t(y) * pixels * 3, size_t(pixels) * 3);
        });
        return image;
    }

    // --- questions -------------------------------------------------------------------------

    std::optional<float> City::Height(const Vec3& at) const
    {
        std::optional<float> height;
        if (std::abs(at.x) > Reach || std::abs(at.y) > Reach) return height;
        for (auto i : sidesIn[size_t(TileOf(at.y)) * Tiles + TileOf(at.x)])
        {
            auto& side = sides[i];
            if (side.kind != Kind::Ground) continue;
            auto &a = corners[side.corners[0]].at, &b = corners[side.corners[1]].at, &c = corners[side.corners[2]].at;
            double area = double(b.x - a.x) * (c.y - a.y) - double(c.x - a.x) * (b.y - a.y);
            if (std::abs(area) < 1e-9) continue;
            double u = (double(at.x - a.x) * (c.y - a.y) - double(c.x - a.x) * (at.y - a.y)) / area, v = (double(b.x - a.x) * (at.y - a.y) - double(at.x - a.x) * (b.y - a.y)) / area;
            if (u < 0 || v < 0 || u + v > 1) continue;
            float z = float(a.z + u * (b.z - a.z) + v * (c.z - a.z));
            height = std::max(z, height.value_or(z));
        }
        return height;
    }

    bool City::Blocked(const Vec3& a, const Vec3& b) const
    {
        int parts = std::max(1, int(std::ceil((b - a).Flat())));
        for (int i = 0; i <= parts; i++)
        {
            Vec3 at = a + (b - a) * (float(i) / float(parts));
            at.z += 1.3f;
            for (auto n : boxesIn[size_t(TileOf(at.y)) * Tiles + TileOf(at.x)])
                if (boxes[n].Has(at)) return true;
        }
        return false;
    }
}

#include "Terrain.h"

#include <array>

#include <zlib.h>

namespace WitcherRun
{
    using Colour = std::array<double, 3>;
    static constexpr Colour Street = { 224, 200, 152 };

    static Colour Mix(const Colour& a, const Colour& b, double part)
    {
        Colour c;
        for (size_t i = 0; i < 3; i++) c[i] = a[i] + (b[i] - a[i]) * part;
        return c;
    }

    /// The colour of a point. east, north: how steep it is. The others: how much of it is so, from 0 to 1.
    static Colour Shade(double east, double north, double water, double blocked, double road, double net)
    {
        // Light from the north-west.
        double light = std::clamp(0.85 + (east - north) * 0.5, 0.45, 1.15);
        road = std::min(road, 1 - blocked);
        auto c = Mix(Mix(Mix({ 172, 176, 140 }, { 190, 178, 146 }, net), { 228, 206, 158 }, road), { 130, 137, 112 }, blocked);
        light += (0.4 - 0.4 * light) * road;
        for (auto& part : c) part *= light;
        // Paler where it is shallow enough to walk through.
        return Mix(c, Mix({ 138, 170, 178 }, { 92, 128, 150 }, blocked), water);
    }

    /// Fewer numbers of two bytes in each direction.
    static Bytes Shrink(const Bytes& all, int to)
    {
        int side = int(std::sqrt(double(all.size() / 2)) + 0.5);
        if (side <= to || size_t(side) * side * 2 > all.size()) return all;
        Bytes less(size_t(to) * to * 2);
        for (int y = 0; y < to; y++)
            for (int x = 0; x < to; x++)
            {
                size_t from = (size_t(y) * side / to * side + size_t(x) * side / to) * 2, i = (size_t(y) * to + x) * 2;
                less[i] = all[from], less[i + 1] = all[from + 1];
            }
        return less;
    }

    std::shared_ptr<const Terrain> Terrain::Load(const std::filesystem::path& game, const std::string& world, const std::atomic<bool>& cancel)
    {
        auto land = Land::Find(world);
        if (!land) return nullptr;
        auto terrain = std::make_shared<Terrain>(*land);
        land->EachTile(game, true, cancel, [&](int x, int y, const Bytes& free, const Bytes& height, const Bytes& paint) {
            terrain->ground.Add(x, y, free, Shrink(height, terrain->PerTile()), Shrink(paint, terrain->PerTile()));
        });
        return cancel || terrain->ground.Side() == 0 ? nullptr : terrain;
    }

    Image Terrain::Picture(const WalkMap* map) const
    {
        int size = land.tiles * PerTile();
        double squares = double(land.tiles) * ground.Side() / size, metres = Reach() * 2 / size;
        std::vector<float> heights(size_t(size) * size);
        std::vector<char> known(heights.size());
        auto square = [&](int i) { return int((i + 0.5) * squares); };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                size_t i = size_t(y) * size + x;
                known[i] = ground.HasTile(square(x), square(y));
                heights[i] = ground.Height(square(x), square(y));
            }
        std::string rgb(heights.size() * 3, '\0');
        auto put = [&](int x, int y, const Colour& c) {
            for (size_t k = 0; k < 3; k++) rgb[(size_t(size - 1 - y) * size + x) * 3 + k] = char(std::clamp(c[k], 0.0, 255.0));
        };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                size_t i = size_t(y) * size + x;
                float h = heights[i];
                double east = x > 0 && x + 1 < size ? (heights[i + 1] - heights[i - 1]) / (2 * metres) : 0;
                double north = y > 0 && y + 1 < size ? (heights[i + size] - heights[i - size]) / (2 * metres) : 0;
                auto kind = known[i] ? ground.At(square(x), square(y)) : Ground::Blocked;
                put(x, y, Shade(east, north, !known[i] || h < 0, kind == Ground::Blocked, ground.Road(square(x), square(y)), kind == Ground::InNet));
            }
        // The roads, and where people walk in towns and over bridges.
        for (int p = 0; map && p < map->Count(); p++)
            for (auto& step : map->From(p))
            {
                if ((step.kind != WalkMap::Kind::Town && step.kind != WalkMap::Kind::Road) || step.to < p) continue;
                Vec3 a = map->At(p), way = map->At(step.to) - a;
                int parts = std::max(1, int(way.Flat() / metres * 1.5));
                for (int i = 0; i <= parts; i++)
                {
                    Vec3 at = a + way * (float(i) / float(parts));
                    int x = int((at.x + Reach()) / metres), y = int((at.y + Reach()) / metres);
                    if (x >= 0 && y >= 0 && x < size && y < size) put(x, y, Street);
                }
            }
        return { size, size, std::move(rgb) };
    }

    void Terrain::Draw(Image& picture, DrawnMap& drawn) const
    {
        int to = PerTile();
        // What is not drawn is off the game's map.
        if (drawn.Any())
            for (char& c : picture.rgb) c = char(static_cast<unsigned char>(c) * 2 / 5);
        for (auto [tx, ty] : drawn.Tiles())
        {
            auto tile = drawn.Tile(tx, ty);
            if (!tile || tile->width < to || tile->height < to) continue;
            for (int y = 0; y < to; y++)
                for (int x = 0; x < to; x++)
                {
                    // All the points that become this one.
                    int x0 = x * tile->width / to, x1 = (x + 1) * tile->width / to, y0 = y * tile->height / to, y1 = (y + 1) * tile->height / to;
                    size_t i = (size_t((land.tiles - 1 - ty) * to + y) * picture.width + tx * to + x) * 3;
                    for (size_t k = 0; k < 3; k++)
                    {
                        int sum = 0;
                        for (int b = y0; b < y1; b++)
                            for (int a = x0; a < x1; a++) sum += static_cast<unsigned char>(tile->rgb[(size_t(b) * tile->width + a) * 3 + k]);
                        picture.rgb[i + k] = char(sum / ((x1 - x0) * (y1 - y0)));
                    }
                }
        }
    }

    // --- a closer look -------------------------------------------------------------------

    Detail::Detail(const std::filesystem::path& game, const Land& land, std::shared_ptr<const WalkMap> m) : land(land), map(std::move(m)), files(game, land)
    {
        auto tile = [&](float metres) { return int(std::floor((metres + land.tiles * land.tile / 2) / land.tile)); };
        for (int p = 0; map && p < map->Count(); p++)
            for (auto& step : map->From(p))
            {
                if ((step.kind != WalkMap::Kind::Town && step.kind != WalkMap::Kind::Road) || step.to < p) continue;
                Vec3 a = map->At(p), b = map->At(step.to);
                for (int x = tile(std::min(a.x, b.x) - 2); x <= tile(std::max(a.x, b.x) + 2); x++)
                    for (int y = tile(std::min(a.y, b.y) - 2); y <= tile(std::max(a.y, b.y) + 2); y++) streets[{ x, y }].emplace_back(p, step.to);
            }
    }

    std::string Detail::Tile(int tx, int ty)
    {
        Bytes free, paint, height;
        {
            std::scoped_lock hold(lock);
            free = files.Free(tx, ty), height = files.Height(tx, ty), paint = files.Paint(tx, ty);
        }
        auto side = [](size_t squares) { return int(std::sqrt(double(squares)) + 0.5); };
        int size = side(height.size() / 2), paints = side(paint.size() / 2), squares = free.size() > 4 ? free[2] | free[3] << 8 : 0; // more may follow after them
        auto whole = [](size_t bytes, int n) { return size_t(n) * n * 2 == bytes; };
        if (size < 8 || size > 2048 || squares < 1 || !whole(height.size(), size) || !whole(paint.size(), paints) || size_t(squares) * squares > (free.size() - 4) * 4) return "";
        double metres = land.tile / size;

        auto at = [&](int x, int y) {
            size_t i = (size_t(y) * size + x) * 2;
            return land.low + (height[i] | height[i + 1] << 8) / 65535.0 * land.range;
        };
        // How steep it is. In most lands the last line of a tile is also the first of the next one, and it is often a little off. So take
        // what is just inside of it.
        auto steep = [&](int x, int y, int dx, int dy) {
            x = std::clamp(x, 2, size - 3), y = std::clamp(y, 2, size - 3);
            return (at(x + dx, y + dy) - at(x - dx, y - dy)) / (2 * metres);
        };
        // How much there is of something around each point, so that its edges are smooth.
        size_t all = size_t(size) * size;
        std::vector<float> blocked(all), net(all), road(all);
        auto soft = [&](std::vector<float>& of) {
            auto old = of;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float sum = 0;
                    for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++) sum += old[size_t(std::clamp(y + j, 0, size - 1)) * size + std::clamp(x + i, 0, size - 1)] * float((2 - std::abs(i)) * (2 - std::abs(j)));
                    of[size_t(y) * size + x] = sum / 16;
                }
        };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                size_t i = size_t(y) * size + x, s = size_t(y * squares / size) * squares + x * squares / size;
                int kind = free[4 + s / 4] >> (s % 4 * 2) & 3;
                blocked[i] = kind == 1 || kind == 3, net[i] = kind == 2;
                if (paints) road[i] = float(land.roads >> (paint[(size_t(y * paints / size) * paints + x * paints / size) * 2] & 31) & 1);
            }
        soft(blocked), soft(net), soft(road);

        // The roads, and where people walk in towns and over bridges, 1.5 m wide.
        std::vector<float> street(all);
        double left = tx * land.tile - land.tiles * land.tile / 2, bottom = ty * land.tile - land.tiles * land.tile / 2, half = std::max(0.75 / metres, 0.7);
        if (auto found = streets.find({ tx, ty }); found != streets.end())
            for (auto [p, q] : found->second)
            {
                double ax = (map->At(p).x - left) / metres - 0.5, ay = (map->At(p).y - bottom) / metres - 0.5, dx = (map->At(q).x - left) / metres - 0.5 - ax, dy = (map->At(q).y - bottom) / metres - 0.5 - ay;
                auto within = [&](double v) { return std::clamp(int(v), 0, size - 1); };
                for (int y = within(ay + std::min(0.0, dy) - half - 1); y <= within(ay + std::max(0.0, dy) + half + 1); y++)
                    for (int x = within(ax + std::min(0.0, dx) - half - 1); x <= within(ax + std::max(0.0, dx) + half + 1); x++)
                    {
                        double t = std::clamp(((x - ax) * dx + (y - ay) * dy) / std::max(dx * dx + dy * dy, 1e-9), 0.0, 1.0);
                        auto& here = street[size_t(y) * size + x];
                        here = std::max(here, float(std::clamp(half + 0.5 - std::hypot(ax + dx * t - x, ay + dy * t - y), 0.0, 1.0)));
                    }
            }

        std::string rgb(all * 3, '\0');
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                size_t i = size_t(y) * size + x;
                auto c = Shade(steep(x, y, 1, 0), steep(x, y, 0, 1), std::clamp(0.5 - at(x, y) * 4, 0.0, 1.0), blocked[i], road[i], net[i]);
                c = Mix(c, Street, street[i]);
                for (size_t k = 0; k < 3; k++) rgb[(size_t(size - 1 - y) * size + x) * 3 + k] = char(std::clamp(c[k], 0.0, 255.0));
            }
        return Png({ size, size, std::move(rgb) });
    }
}

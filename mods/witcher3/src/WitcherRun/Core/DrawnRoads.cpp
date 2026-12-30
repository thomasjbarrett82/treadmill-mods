#include "Core/DrawnRoads.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <future>
#include <thread>

namespace WitcherRun
{
    using Bytes = std::vector<std::uint8_t>;

    // Found by trying them on the drawings of all five lands. Lightness goes from 0 to 255, and the rest is in metres.
    static constexpr double Darker = 22;                   // than the road, on both sides
    static constexpr double Sharp = 0.7;                   // the part of that within a metre
    static constexpr double Narrowest = 1.4, Widest = 10;
    static constexpr double Follow = 20, StepLength = 2;   // how far a strip must go on
    static constexpr double Vary = 1.7;                    // how much wider or narrower it may become
    static constexpr double Shortest = 30;                 // of a whole road
    static constexpr int Darkest = 70;

    namespace
    {
        /// How light each point is. What has not the colour of a road, such as water, trees and roofs, counts as dark. The south comes first.
        Bytes Lightness(const DrawnTile& tile)
        {
            int size = tile.width;
            Bytes light(size_t(size) * size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    auto part = [&](size_t k) { return int(static_cast<unsigned char>(tile.rgb[(size_t(size - 1 - y) * size + x) * 3 + k])); };
                    int r = part(0), g = part(1), b = part(2), all = (r + g + b) / 3;
                    bool sandy = r + 8 >= g && g >= b && r - b >= 8 && r - b < 100 && r - g < 55;
                    light[size_t(y) * size + x] = std::uint8_t(sandy && all > Darkest ? all : all / 4 + 1);
                }
            return light;
        }

        /// A tile with some of those around it.
        class Window
        {
        public:
            template <class T> Window(int size, int margin, double metres, T&& light)
                : margin(margin), width(size + 2 * margin), metres(metres), reach(int(9 / metres)), edge(std::max(2, int(1 / metres + 0.5))), points(size_t(width) * width)
            {
                Bytes raw(points.size());
                for (int y = 0; y < width; y++)
                    for (int x = 0; x < width; x++) raw[size_t(y) * width + x] = light(x - margin, y - margin);
                for (int y = 1; y + 1 < width; y++)
                    for (int x = 1; x + 1 < width; x++)
                    {
                        size_t i = size_t(y) * width + x;
                        points[i] = std::uint8_t((raw[i] * 2 + raw[i - 1] + raw[i + 1] + raw[i - size_t(width)] + raw[i + size_t(width)]) / 6);
                    }
            }

            /// Whether a strip goes through this point of the tile.
            bool Strip(int x, int y) const
            {
                static constexpr double Ways[][2] = { { 1, 0 }, { 0.92, 0.38 }, { 0.71, 0.71 }, { 0.38, 0.92 }, { 0, 1 }, { -0.38, 0.92 }, { -0.71, 0.71 }, { -0.92, 0.38 } };
                int light = At(x, y);
                if (light < Darkest) return false;
                for (auto& [dx, dy] : Ways)
                {
                    int left = Edge(x, y, dx, dy, light), right = left ? Edge(x, y, -dx, -dy, light) : 0;
                    double wide = left + right;
                    if (!right || wide * metres < Narrowest || wide * metres > Widest) continue;
                    double mx = x + dx * (left - right) / 2, my = y + dy * (left - right) / 2;
                    if (Along(mx, my, -dy, dx, light, wide) + Along(mx, my, dy, -dx, light, wide) >= Follow) return true;
                }
                return false;
            }

        private:
            int At(double x, double y) const
            {
                int i = int(std::lround(x)) + margin, j = int(std::lround(y)) + margin;
                return i < 0 || j < 0 || i >= width || j >= width ? 0 : points[size_t(j) * width + i];
            }

            /// How many points it is to the edge of the strip in this direction, or 0 if it has no sharp one.
            int Edge(double x, double y, double dx, double dy, int light) const
            {
                for (int k = 1; k <= reach; k++)
                {
                    int here = At(x + dx * k, y + dy * k);
                    if (here > light + Darker * 0.7) return 0;
                    if (here >= light - Darker) continue;
                    int in = std::max(0, k - edge), inside = At(x + dx * in, y + dy * in), outside = At(x + dx * (k + 2), y + dy * (k + 2));
                    return inside - std::min(here, outside) > Darker * Sharp && outside < light - Darker * 0.8 ? k : 0;
                }
                return 0;
            }

            /// How many metres the strip goes on in this direction, up to Follow. It may bend, and be hidden for a few metres.
            double Along(double x, double y, double dx, double dy, int light, double wide) const
            {
                double length = 0, step = StepLength / metres;
                int missed = 0;
                for (double gone = StepLength; gone <= Follow; gone += StepLength)
                {
                    x += dx * step, y += dy * step;
                    int here = At(x, y), left = 0, right = 0;
                    if (std::abs(here - light) < Darker * 1.2) left = Edge(x, y, -dy, dx, here), right = left ? Edge(x, y, dy, -dx, here) : 0;
                    if (!right || left + right > wide * Vary || left + right < wide / Vary)
                    {
                        if (++missed > 2) break;
                        continue;
                    }
                    missed = 0;
                    length += StepLength;
                    // Back to the middle, and turn with it.
                    double off = std::clamp((left - right) / 2.0, -step / 2, step / 2), sx = -dy * off, sy = dx * off;
                    x += sx, y += sy;
                    dx += sx / step / 2, dy += sy / step / 2;
                    double n = std::hypot(dx, dy);
                    dx /= n, dy /= n;
                }
                return length;
            }

            int margin, width;
            double metres;
            int reach, edge; // points
            Bytes points;
        };

        /// Does the work for each number up to count on several threads, but leaves some of the processor to the game.
        template <class T> void Share(size_t count, const std::atomic<bool>& cancel, T&& work)
        {
            std::atomic<size_t> next = 0;
            std::vector<std::future<void>> workers;
            for (unsigned i = 0; i < std::clamp(std::thread::hardware_concurrency() / 2, 1u, 6u); i++)
                workers.push_back(std::async(std::launch::async, [&] {
                    for (size_t n; !cancel && (n = next++) < count;) work(n);
                }));
            for (auto& w : workers) w.wait(); // all of them, before any error leaves here
            for (auto& w : workers) w.get();
        }
    }

    DrawnRoads::DrawnRoads(const std::vector<std::pair<int, int>>& tiles, const Source& source, int across, double tile, const std::atomic<bool>& cancel) : across(across)
    {
        std::vector<Bytes> light(size_t(across) * across);
        std::vector<int> sizes(tiles.size());
        Share(tiles.size(), cancel, [&](size_t n) {
            auto [x, y] = tiles[n];
            auto picture = x < 0 || y < 0 || x >= across || y >= across ? std::nullopt : source(x, y);
            if (!picture || picture->width != picture->height || picture->width < 64) return;
            sizes[n] = picture->width;
            light[size_t(y) * across + x] = Lightness(*picture);
        });
        int size = tiles.empty() ? 0 : *std::ranges::max_element(sizes);
        if (cancel || size == 0) return;

        // One cell for two points in each direction.
        std::vector<std::vector<int>> found(tiles.size());
        int half = size / 2, whole = half * across;
        double metres = tile / size;
        Share(tiles.size(), cancel, [&](size_t n) {
            auto [tx, ty] = tiles[n];
            if (sizes[n] != size) return;
            Window window(size, int((Follow + Widest) / metres), metres, [&](int x, int y) -> std::uint8_t {
                int gx = tx * size + x, gy = ty * size + y;
                if (gx < 0 || gy < 0 || gx >= across * size || gy >= across * size) return 0;
                auto& of = light[size_t(gy / size) * across + gx / size];
                return of.size() == size_t(size) * size ? of[size_t(gy % size) * size + gx % size] : std::uint8_t(0);
            });
            for (int y = 0; y < half; y++)
                for (int x = 0; x < half; x++)
                    if (window.Strip(x * 2, y * 2)) found[n].push_back((ty * half + y) * whole + tx * half + x);
        });
        if (cancel) return;

        cells = whole;
        roads.resize(size_t(cells) * cells), drawn.resize(size_t(across) * across);
        for (size_t n = 0; n < tiles.size(); n++)
        {
            if (sizes[n] == size) drawn[size_t(tiles[n].second) * across + tiles[n].first] = true;
            for (int i : found[n]) roads[size_t(i)] = true;
        }
        OnlyLong(metres * 2, cancel);
    }

    /// Takes away what does not hang together for long enough. metres: the size of a cell.
    void DrawnRoads::OnlyLong(double metres, const std::atomic<bool>& cancel)
    {
        auto left = roads;
        int gap = std::max(1, int(1.5 / metres + 0.5));
        std::vector<int> open;
        for (size_t start = 0; start < left.size() && !cancel; start++)
        {
            if (!left[start]) continue;
            left[start] = false;
            open = { int(start) };
            int west = cells, east = 0, south = cells, north = 0;
            for (size_t i = 0; i < open.size(); i++)
            {
                int x = open[i] % cells, y = open[i] / cells;
                west = std::min(west, x), east = std::max(east, x), south = std::min(south, y), north = std::max(north, y);
                for (int j = std::max(0, y - gap); j <= std::min(cells - 1, y + gap); j++)
                    for (int k = std::max(0, x - gap); k <= std::min(cells - 1, x + gap); k++)
                        if (int next = j * cells + k; left[size_t(next)]) left[size_t(next)] = false, open.push_back(next);
            }
            double length = std::hypot(east - west, north - south) * metres, area = double(open.size()) * metres * metres;
            // Nor what is as wide as it is long, or only dots.
            if (length < Shortest || area > length * length * 0.6 || area < length)
                for (int i : open) roads[size_t(i)] = false;
        }
    }
}

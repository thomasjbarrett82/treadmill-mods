#pragma once

#include <atomic>
#include <cstring>
#include <functional>
#include <map>
#include <span>

#include "Core/Basics.h"
#include "Core/Bundle.h"
#include "Core/DrawnRoads.h"

namespace WitcherRun
{
    /// One of the game's lands, as its files need to be read.
    struct Land
    {
        std::string_view name, folder;
        int tiles;                 // in each direction; the middle of the land is at 0, 0
        double tile;               // metres
        double low, range;         // heights
        std::uint32_t roads;       // the ground textures that are used for roads and paths

        /// Null if it is not known.
        static const Land* Find(std::string_view name);
        std::filesystem::path Runtime(const std::filesystem::path& game) const;

        /// Calls for each tile, with where it is free, how high it is and what it is painted with. Tiles where nobody can walk, such as
        /// the sea, are left out unless everywhere is true.
        void EachTile(const std::filesystem::path& game, bool everywhere, const std::atomic<bool>& cancel,
            const std::function<void(int x, int y, const Bytes& free, const Bytes& height, const Bytes& paint)>& call) const;
    };

    /// The files of the ground of a land, tile by tile. For one thread at a time.
    class LandTiles
    {
    public:
        LandTiles(const std::filesystem::path& game, const Land& land);
        using Names = std::map<std::pair<int, int>, std::pair<std::string, std::string>>;
        /// The tiles that there are, east and north, with their files.
        const Names& All() const { return names; }
        /// Empty if there is no such tile.
        Bytes Free(int x, int y) { return Read(runtime, x, y, true, ""); }
        Bytes Height(int x, int y) { return Read(buffers, x, y, false, "1.buffer"); }
        Bytes Paint(int x, int y) { return Read(buffers, x, y, false, "2.buffer"); }

    private:
        Bytes Read(Bundle& from, int x, int y, bool free, const char* end);
        Bundle runtime, buffers;
        Names names;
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
        /// Whether it is painted as a road or a path.
        bool Painted(int x, int y) const
        {
            auto t = Tile(x, y);
            return t && t->paints && land.roads >> (Number(t->paint, t->paints, x, y) & 31) & 1;
        }
        /// Whether the game's drawing has a road there.
        bool Drawn(int x, int y) const { return Inside(x, y) && drawing.Road(Share(x), Share(y)); }
        /// Whether there is a drawing of this place, with roads or without.
        bool HasDrawing(int x, int y) const { return Inside(x, y) && drawing.Drawn(Share(x), Share(y)); }
        bool Road(int x, int y) const { return Painted(x, y) || Drawn(x, y); }
        void Take(DrawnRoads roads) { drawing = std::move(roads); }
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
        bool Inside(int x, int y) const { return x >= 0 && y >= 0 && x < side * land.tiles && y < side * land.tiles; }
        /// Where the middle of a square is, as a part of the land.
        double Share(int i) const { return (i + 0.5) / (double(side) * land.tiles); }
        const Part* Tile(int x, int y) const
        {
            if (!Inside(x, y)) return nullptr;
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
        DrawnRoads drawing;
        int side = 0;
    };
}

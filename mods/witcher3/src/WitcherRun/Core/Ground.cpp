#include "Core/Ground.h"

#include <algorithm>
#include <charconv>
#include <map>

namespace WitcherRun
{
    namespace
    {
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

    const Land* Land::Find(std::string_view name)
    {
        auto land = std::ranges::find(Lands, name, &Land::name);
        return land == std::end(Lands) ? nullptr : land;
    }

    static std::filesystem::path Bundles(const std::filesystem::path& game) { return game / "content" / "content0" / "bundles"; }

    std::filesystem::path Land::Runtime(const std::filesystem::path& game) const { return Bundles(game) / std::format("world_{}_runtime.bundle", name); }

    LandTiles::LandTiles(const std::filesystem::path& game, const Land& land)
        : runtime(land.Runtime(game), std::string(land.folder) + "navi_cooked\\terrain_"), buffers(Bundles(game) / "buffers.bundle", std::string(land.folder) + "terrain_tiles\\")
    {
        std::map<std::pair<int, int>, std::string> ground;
        for (auto& file : buffers.Names())
            if (file.ends_with(".w2ter.1.buffer"))
                if (auto n = Numbers(file, "tile_", "_x_")) ground[{ n->second, n->first }] = file.substr(0, file.size() - 8);
        for (auto& file : runtime.Names())
            if (file.ends_with(".navtile"))
                if (auto n = Numbers(file, "terrain_", "x"))
                    if (auto found = ground.find(*n); found != ground.end()) names[*n] = { file, found->second };
    }

    Bytes LandTiles::Read(Bundle& from, int x, int y, bool free, const char* end)
    {
        auto found = names.find({ x, y });
        return found == names.end() ? Bytes{} : from.Read((free ? found->second.first : found->second.second) + end);
    }

    void Land::EachTile(const std::filesystem::path& game, bool everywhere, const std::atomic<bool>& cancel,
        const std::function<void(int, int, const Bytes&, const Bytes&, const Bytes&)>& call) const
    {
        LandTiles files_(game, *this);
        for (auto& [at, names] : files_.All())
        {
            if (cancel) return;
            auto [x, y] = at;
            auto free = files_.Free(x, y);
            // Much of a land is sea: nothing is free.
            if (free.size() < 5 || (!everywhere && std::all_of(free.begin() + 4, free.end(), [](auto b) { return b == 0x55; }))) continue;
            call(x, y, free, files_.Height(x, y), files_.Paint(x, y));
        }
    }
}

#include "Game.h"

#include "City.h"
#include "Core/Places.h"

namespace CourseBuilder
{
    const Program TheProgram{ "Cyberpunk 2077", L"CYBERPUNK_DIR", L"C:/Program Files (x86)/Steam/steamapps/common/Cyberpunk 2077", "bin/x64/Cyberpunk2077.exe" };

    class CityWorld : public World
    {
    public:
        static std::shared_ptr<const World> Load(const std::filesystem::path& game, const std::atomic<bool>& cancel)
        {
            constexpr int Overview = 64, Close = 1024; // pixels a tile
            auto world = std::make_shared<CityWorld>();
            Archives archives(game);
            world->map = WalkMap::Load(archives, cancel);
            if (!world->map) return nullptr;
            world->city = City::Load(archives, world->map, cancel);
            if (!world->city || cancel) return nullptr;
            for (auto& p : Place::All()) world->signs.push_back({ std::string(p.name), p.at });
            world->reach = City::Reach, world->tiles = City::Tiles;
            world->finest = City::Reach * 2 / City::Tiles / Overview;
            world->looks = { { "city", "City" } };
            world->whole = Png(world->city->Picture(Overview));
            world->close = Close;
            return world;
        }

        std::string Picture(const std::string& look) const override { return look == "city" ? whole : ""; }
        std::string Tile(const std::string& look, int x, int y) const override { return look == "city" ? Png(city->Tile(x, y, close)) : ""; }
        std::optional<float> Height(const Vec3& at) const override { return city->Height(at); }
        std::string Straight(std::vector<Vec3>& line) const override
        {
            return city->Blocked(line.front(), line.back()) ? "may go through a building, and the autopilot does not go around it" : "";
        }
        std::string Routed(const std::vector<Vec3>& line) const override
        {
            double metres = 0;
            auto highway = [&](const Vec3& at) { int p = map->Nearest(at, 1); return p != WalkMap::None && map->KindAt(p) == WalkMap::Kind::Highway; };
            for (size_t i = 1; i < line.size(); i++)
                if (highway(line[i - 1]) && highway(line[i])) metres += (line[i] - line[i - 1]).Flat();
            return metres < 30 ? "" : std::format("goes along a highway for {:.0f} m, among the cars", metres);
        }

    private:
        std::shared_ptr<const City> city;
        std::string whole;
        int close = 0;
    };

    Game OpenGame(const std::filesystem::path& folder, const std::filesystem::path&)
    {
        Game game;
        game.title = "CyberRun course builder";
        game.worlds = { { "night_city", "Night City" } };
        game.worldWord = "City", game.signWord = "Place", game.usual = "Pavements", game.way = "pavement";
        game.levels = game.indexed = true;
        game.load = [folder](const std::string&, const std::atomic<bool>& cancel) { return CityWorld::Load(folder, cancel); };
        return game;
    }
}

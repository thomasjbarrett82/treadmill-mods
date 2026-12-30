#include "Game.h"

#include <Windows.h>

#include "Core/Places.h"
#include "LoadOrder.h"
#include "Terrain.h"

namespace CourseBuilder
{
    const Program TheProgram{ "Skyrim Special Edition", L"SKYRIM_DIR", L"C:/Program Files (x86)/Steam/steamapps/common/Skyrim Special Edition", "SkyrimSE.exe" };

    class SkyrimWorld : public World
    {
    public:
        static std::shared_ptr<const World> Load(const std::vector<std::filesystem::path>& plugins, const std::atomic<bool>& cancel)
        {
            auto world = std::make_shared<SkyrimWorld>();
            auto nav = NavMap::Load(plugins, { "Skyrim.esm", Tamriel }, cancel);
            if (!nav) return nullptr;
            world->map = std::make_shared<WalkMap>(nav);
            world->terrain = Terrain::Load(plugins, nav, cancel);
            if (!world->terrain) return nullptr;
            for (auto& p : Place::All())
                if (p.world == Tamriel) world->Name(p.name, p.at);
            for (auto& s : Sight::All()) world->Name(s.name, s.at);
            world->reach = Terrain::Reach, world->tiles = Terrain::Tiles;
            world->whole = Png(world->terrain->Picture());
            world->finest = Terrain::Reach * 2 / (Terrain::Side - 1);
            world->looks = { { "map", "Map" } };
            return world;
        }

        std::string Picture(const std::string& look) const override { return look == "map" ? whole : ""; }
        std::string Tile(const std::string& look, int x, int y) const override { return look == "map" ? Png(terrain->Tile(x, y, 512)) : ""; }
        std::optional<float> Height(const Vec3& at) const override { return terrain->Height(at.x, at.y); }

        std::string Straight(std::vector<Vec3>& line) const override
        {
            for (size_t i = 1; i + 1 < line.size(); i++)
                if (auto ground = Height(line[i])) line[i].z = *ground;
            double metres = 0;
            Along(line, [&](const Vec3& at, double step) { if (map->nav->Nearest(InUnits(at), 1.5, false, NavMap::None, false) == NavMap::None) metres += step; });
            return metres < 5 ? "" : std::format("goes over ground that is too steep or blocked for {:.0f} m, and the autopilot does not go around it", metres);
        }
        std::string Routed(const std::vector<Vec3>& line) const override
        {
            double metres = 0;
            Along(line, [&](const Vec3& at, double step) {
                if (int t = map->nav->Nearest(InUnits(at), 3, false); t != NavMap::None && map->nav->At(t).flags & NavMap::Water) metres += step;
            });
            return metres < 10 ? "" : std::format("goes through water for {:.0f} m", metres);
        }

    private:
        void Name(std::string_view name, const Vec3& at)
        {
            if (!std::ranges::contains(signs, name, &Sign::name)) signs.push_back({ std::string(name), Metres(at) });
        }

        /// Calls take(point, metres) every few metres.
        template <class F>
        static void Along(const std::vector<Vec3>& line, F take)
        {
            for (size_t i = 1; i < line.size(); i++)
            {
                Vec3 way = line[i] - line[i - 1];
                int parts = std::max(1, int(std::ceil(way.Flat() / 3)));
                for (int k = 0; k < parts; k++) take(line[i - 1] + way * ((float(k) + 0.5f) / float(parts)), way.Flat() / parts);
            }
        }

        std::shared_ptr<const Terrain> terrain;
        std::string whole;
    };

    Game OpenGame(const std::filesystem::path& folder, const std::filesystem::path& documents)
    {
        Game game;
        game.title = "SkyRun course builder";
        game.worlds = { { "tamriel", "Skyrim" } };
        game.worldWord = "World", game.signWord = "Place", game.usual = "Roads", game.way = "road";
        game.indexed = true;
        // The list is in a folder with the same name as the one for the settings.
        wchar_t local[MAX_PATH]{};
        GetEnvironmentVariableW(L"LOCALAPPDATA", local, MAX_PATH);
        auto list = std::filesystem::path(local) / documents.filename() / "Plugins.txt";
        game.load = [folder, list](const std::string&, const std::atomic<bool>& cancel) { return SkyrimWorld::Load(LoadOrder(folder, list), cancel); };
        return game;
    }
}

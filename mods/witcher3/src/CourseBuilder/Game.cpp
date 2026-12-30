#include <future>

#include "Core/Tours.h"
#include "Game.h"
#include "GameText.h"
#include "Pins.h"
#include "Terrain.h"

namespace CourseBuilder
{
    const Program TheProgram{ "The Witcher 3", L"WITCHER3_DIR", L"C:/Program Files (x86)/Steam/steamapps/common/The Witcher 3", "content/content0/bundles/buffers.bundle" };

/// The language of the game's texts, as set in the game.
static std::string Language(const std::filesystem::path& documents)
{
    for (auto name : { "dx12user.settings", "user.settings" })
        if (auto text = Files::Read(documents / "The Witcher 3" / name))
            for (size_t at = text->find("TextLanguage="); at != std::string::npos; at = text->find("TextLanguage=", at + 1))
            {
                if (at > 0 && (*text)[at - 1] != '\n') continue; // RequestedTextLanguage
                auto value = Text::Lower(Text::Trim(std::string_view(*text).substr(at + 13, text->find('\n', at) - at - 13)));
                if (!value.empty() && value.size() < 8 && std::ranges::all_of(value, [](char c) { return c >= 'a' && c <= 'z'; })) return value;
            }
    return "en";
}

    /// A land. Its looks: the game's own drawing, and the ground as we draw it.
    class LandWorld : public World
    {
    public:
        static std::shared_ptr<const World> Load(const std::filesystem::path& game, const std::string& id, const GameText& texts, const std::atomic<bool>& cancel)
        {
            auto world = std::make_shared<LandWorld>();
            auto terrain = std::async(std::launch::async, [&] { return Terrain::Load(game, id, cancel); });
            world->map = WalkMap::Load(game, id, cancel);
            world->terrain = terrain.get();
            if (!world->map || !world->terrain || cancel) return nullptr;
            auto& land = world->terrain->land;
            world->id = id;
            world->places = Pin::Places(game, id, texts);
            for (auto& p : world->places) world->signs.push_back({ p.name, p.at });
            world->reach = world->terrain->Reach();
            world->tiles = land.tiles;
            world->finest = land.tile / world->terrain->PerTile();
            auto picture = world->terrain->Picture(world->map.get());
            auto packed = std::async(std::launch::async, [picture] { return Png(picture); });
            world->drawn = std::make_unique<DrawnMap>(game, land);
            if (world->drawn->Any())
            {
                world->terrain->Draw(picture, *world->drawn);
                world->drawing = Png(picture);
                world->looks.push_back({ "drawn", "Drawn" });
            }
            world->looks.push_back({ "ground", "Where one can walk" });
            world->picture = packed.get();
            world->detail = std::make_unique<Detail>(game, land, world->map);
            return world;
        }

        std::string Picture(const std::string& look) const override { return look == "drawn" ? drawing : look == "ground" ? picture : ""; }
        std::string Tile(const std::string& look, int x, int y) const override
        {
            if (look == "ground") return detail->Tile(x, y);
            auto image = look == "drawn" ? drawn->Tile(x, y) : std::nullopt;
            return image ? Png({ image->width, image->height, std::move(image->rgb) }) : "";
        }
        std::optional<float> Height(const Vec3& at) const override { return terrain->Height(at); }
        std::string Straight(std::vector<Vec3>& line) const override
        {
            bool town = false;
            for (size_t i = 0; i < line.size(); i++)
            {
                if (i > 0 && i + 1 < line.size()) line[i].z = terrain->Height(line[i]);
                town |= terrain->At(line[i]) == Ground::InNet;
            }
            if (!terrain->Clear(line.front(), line.back())) return "goes over ground where nobody can walk, and the autopilot does not go around it";
            return town ? "goes straight through a village or over a bridge, where walls may be in the way" : "";
        }
        std::vector<Course> Courses(const std::atomic<bool>& cancel) const override { return Tours(id, places, *map, cancel); }

    private:
        std::string id, picture, drawing;
        std::vector<Place> places;
        std::shared_ptr<const Terrain> terrain;
        std::unique_ptr<Detail> detail; // these two look after their own locks
        std::unique_ptr<DrawnMap> drawn;
    };

    Game OpenGame(const std::filesystem::path& folder, const std::filesystem::path& documents)
    {
        Game game;
        game.title = "WitcherRun course builder";
        game.worlds = { { "prolog_village", "White Orchard" }, { "novigrad", "Velen and Novigrad" }, { "skellige", "Skellige" }, { "kaer_morhen", "Kaer Morhen" }, { "bob", "Toussaint" } };
        game.worldWord = "Land", game.signWord = "Signpost or harbour", game.usual = "Roads", game.way = "road";
        auto texts = std::make_shared<const GameText>(GameText::Load(folder, Language(documents)));
        game.load = [folder, texts](const std::string& world, const std::atomic<bool>& cancel) { return LandWorld::Load(folder, world, *texts, cancel); };
        return game;
    }
}

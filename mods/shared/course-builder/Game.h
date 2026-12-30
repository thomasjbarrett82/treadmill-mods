#pragma once

#include <atomic>
#include <functional>
#include <memory>

// Each mod has its own Mod.h, which brings in its Core and says which one it is: namespace Mod.
#include "Mod.h"

namespace CourseBuilder
{
    using namespace Mod;

    /// Somewhere with a name on the map.
    struct Sign
    {
        std::string name;
        Vec3 at;
    };

    /// What the page calls something, by the name that it is asked for with.
    struct Choice { std::string id, name; };

    /// One world of a game, once it has been read. It is a square around 0, 0, in so many tiles a side. May be used from several threads.
    class World
    {
    public:
        virtual ~World() = default;
        std::shared_ptr<const WalkMap> map; // never null
        std::vector<Sign> signs;
        double reach = 0;  // from the middle to the edge, in metres
        int tiles = 1;
        double finest = 1; // metres between the points of the picture of the whole world: closer up, the page asks for tiles
        std::vector<Choice> looks; // ways to draw it, the best one first

        /// PNGs with north at the top, or empty if there is none. Tiles are counted from the west and from the south.
        virtual std::string Picture(const std::string& look) const = 0;
        virtual std::string Tile(const std::string& look, int x, int y) const = 0;
        /// Of the ground, if that is known.
        virtual std::optional<float> Height(const Vec3& at) const = 0;
        /// line: points straight from one place to another, whose heights this may correct. Returns what may go wrong, as "goes through
        /// a wall", or empty.
        virtual std::string Straight(std::vector<Vec3>& line) const = 0;
        /// The same for a way that the autopilot finds.
        virtual std::string Routed(const std::vector<Vec3>&) const { return ""; }
        /// Courses that the mod makes itself.
        virtual std::vector<Course> Courses(const std::atomic<bool>&) const { return {}; }
    };

    /// What differs between the games.
    struct Game
    {
        std::string title;         // of the page
        std::vector<Choice> worlds;
        std::string worldWord, signWord; // such as "Land", and what one can search for
        std::string usual, way;    // where the autopilot walks if not Direct, such as "Roads", and one of them
        /// Whether streets lie above streets, so that a waypoint may need another height.
        bool levels = false;
        /// Whether the courses that courses.json lists came with the mod. They can then only be copied, as the next install writes them again.
        bool indexed = false;
        /// Null if cancelled or if the game's files cannot be read. Takes some seconds.
        std::function<std::shared_ptr<const World>(const std::string& world, const std::atomic<bool>& cancel)> load;
    };

    /// How to find the game.
    struct Program
    {
        const char* game;          // its name
        const wchar_t* variable;   // may hold its folder
        const wchar_t* usual;      // where Steam puts it
        const char* proof;         // a file that is always in it
    };
    // Each mod's Game.cpp has these.
    extern const Program TheProgram;
    /// documents: the user's.
    Game OpenGame(const std::filesystem::path& folder, const std::filesystem::path& documents);

    /// The world that a course is in. Mods for games with only one do not say.
    template <class C>
    std::string WorldOf(const C& course, const Game& game)
    {
        if constexpr (requires { course.world; }) return course.world;
        else return game.worlds.front().id;
    }
    template <class C>
    void SetWorld(C& course, const std::string& world)
    {
        if constexpr (requires { course.world; }) course.world = world;
    }
}

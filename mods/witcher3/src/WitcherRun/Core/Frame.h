#pragma once

#include <vector>

#include "Core/Places.h"
#include "Core/Sidestep.h"

namespace WitcherRun
{
    /// What the script says about the game, once in each frame. Headings are clockwise from north.
    struct GameState
    {
        double elapsed = 0;
        bool loaded = false;    // in a game, not in the main menu
        bool paused = false;    // a menu of the game or a loading screen
        bool overlay = false;   // TW3SE's own menu has the keyboard
        bool canMove = false;   // on foot, and not in a scene
        bool sprinting = false;
        /// The land we are in, such as "novigrad": Velen and Novigrad are one. Positions mean nothing without it.
        std::string world;
        Vec3 at;
        double heading = 0;
        double camera = 0;      // where the camera points
        double rate = 1;        // how fast the animations run because of us
        int hour = 0;
        std::optional<Vec3> marker; // where the player's waypoint on the map is
        /// How high the ground is here and 10 and 20 m ahead, if it was asked for and found.
        std::vector<double> ground;
        /// The answer to Orders::pathTo: a way around what is near.
        int pathId = 0;
        std::vector<Vec3> path;
        /// The answer to Orders::wantPlaces.
        std::optional<std::vector<Place>> places;
        bool looked = false;    // the player moves the camera
        /// The answer to Orders::see: how near to the point the view gets before something blocks it, 0 = all the way.
        int seeId = 0;
        double seeMissing = 0;
        /// The answer to Orders::feel.
        std::optional<Surroundings> around;

        /// Throws if the script and the plugin do not belong together.
        static GameState Parse(std::string_view json);
        /// In percent, or none if unknown. Walls, bridges and drops are not hills.
        std::optional<double> Slope() const;
    };

    /// What the script must do and show.
    struct Orders
    {
        struct Jump { Vec3 at; double heading; };
        /// Moves Geralt as if someone held the left stick of a controller.
        struct Go
        {
            enum class Kind { Walk, Run, Sprint } kind = Kind::Walk;
            double rate = 1;               // how fast the animations run
            std::optional<double> heading; // none = away from the camera, so the player steers with the mouse
        };
        struct View { double heading = 0; std::optional<double> up; };
        struct Line { std::string title, value; };
        struct MenuView
        {
            std::string title, description;
            std::vector<Line> lines; // those that fit
            int selected = 0, above = 0, below = 0; // how many more there are
        };

        std::optional<Go> go;
        bool friendly = false, unhurt = false, rested = false;
        bool wantGround = false, wantPlaces = false;
        std::optional<Jump> jump;
        std::optional<Vec3> pathTo;
        int pathId = 0;
        /// Turns the camera, or leaves it to the game and the player.
        std::optional<View> view;
        std::optional<Vec3> see; // can this be seen?
        int seeId = 0;
        std::optional<Sidestep::Question> feel; // what is in our way?
        std::optional<std::string> weather;
        std::optional<int> hour;
        std::vector<std::string> notices;
        std::string hud, label;
        std::vector<Vec3> dots;
        std::optional<Vec3> goal;
        std::optional<MenuView> menu;

        std::string Json() const;
    };
}

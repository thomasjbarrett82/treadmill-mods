#pragma once

#include <vector>

#include "Core/Basics.h"
#include "Core/Sidestep.h"

namespace CyberRun
{
    /// What the script says about the game, once in each frame.
    struct GameState
    {
        double elapsed = 0;
        bool loaded = false;    // in a game, not in the main menu
        bool paused = false;    // a menu of the game or a loading screen
        bool overlay = false;   // Cyber Engine Tweaks has the keyboard
        bool canMove = false;   // on foot, and not in a scene
        bool sprinting = false;
        Vec3 at;
        double heading = 0;     // clockwise from north
        double topSpeed = 0;    // metres per second, as the game has it now
        double added = 0;       // how much of that is ours
        int hour = 0;
        std::optional<Vec3> marker; // where the player's pin on the map is
        /// How high the ground is here and 10 and 20 m ahead, if it was asked for and found.
        std::vector<double> ground;
        /// The game's own answer to Orders::pathTo: a way around what is near.
        int pathId = 0;
        std::vector<Vec3> path;
        bool looked = false;    // the player has moved the mouse or the stick up or down. Sideways could be us
        double camera = 0;      // where the camera points, as heading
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
        struct Line { std::string title, value; };
        struct MenuView
        {
            std::string title, description;
            std::vector<Line> lines; // those that fit
            int selected = 0, above = 0, below = 0; // how many more there are
        };

        double add = 0;          // to the top speed
        bool unseen = false, unhurt = false, rested = false;
        bool wantGround = false;
        std::optional<Jump> jump;
        std::optional<Vec3> pathTo;
        int pathId = 0;
        /// Turns the view away from where the body faces: degrees to the right, and up.
        double lookSide = 0, lookUp = 0;
        std::optional<Vec3> see; // can this be seen?
        int seeId = 0;
        std::optional<Sidestep::Question> feel; // what is in our way?
        std::optional<std::string> weather; // "" gives it back to the game
        std::optional<int> hour;
        std::vector<std::string> notices;
        std::string hud, label;
        std::vector<Vec3> dots;
        std::optional<Vec3> goal;
        std::optional<MenuView> menu;

        std::string Json() const;
    };
}

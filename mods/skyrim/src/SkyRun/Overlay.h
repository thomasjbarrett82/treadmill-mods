#pragma once

#include <deque>
#include <mutex>
#include <vector>

#include "Core/Menu.h"

namespace SkyRun
{
    /// Draws the mod's texts, its menu and the way ahead on top of the game. The game's thread says what to show.
    class Overlay
    {
    public:
        /// Starts drawing. Once, when the game has a window.
        void Install();

        /// Shows a message for a few seconds.
        void Notice(const std::string& text);
        /// Call every frame of play with everything there is to see: what is not repeated disappears, as when the game is paused.
        void Hud(const std::string& text);
        /// The autopilot's path and the next waypoint, in the game's world.
        void Way(std::vector<Vec3> dots, const std::optional<Vec3>& goal, const std::string& label);
        /// Takes over what the menu shows now.
        void Menu(const MenuStack& menu);

        /// For the game's drawing.
        void Draw(void* swapChain);

    private:
        struct Panel
        {
            struct Line { std::string title, value; bool selected; };
            std::string title, footer, description;
            std::vector<Line> lines;
        };
        void DrawPanel(float left, float top, float width, float unit);
        void DrawWay(float width, float height, float unit);

        std::mutex gate; // guards what follows
        struct Message { std::string text; Stopwatch age; };
        std::deque<Message> notices;
        std::string hud, label;
        std::optional<Panel> panel;
        std::vector<Vec3> dots;
        std::optional<Vec3> goal;
        Stopwatch sinceHud, sinceWay;
        bool ready = false, failed = false;
    };
}

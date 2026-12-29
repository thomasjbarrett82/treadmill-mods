#pragma once

#include "Core/Pace.h"
#include "Settings.h"

namespace SkyRun
{
    /// Moves the character: presses "forward" for the player, at the speed of the belt.
    class Mover
    {
    public:
        explicit Mover(const ModSettings& settings) : settings(settings) {}

        /// Changes the game's code so that the speed can be set. Once, when the game has started.
        static void Install();

        /// Forward, for this frame. Without Face the game itself steers with the camera.
        void Walk(const PaceSelector& pace);
        /// Turns the character towards this heading, no faster than a person would.
        void Face(double heading, double elapsed);
        /// Stops our movement and puts the game's own behaviour back.
        void Halt();
        bool Moving() const { return moving; }
        /// Whether people and beasts ignore the player. Call every frame while on, as it also ends fights.
        void Unnoticed(bool on);
        /// Whether nothing can hurt the player: the game's own god mode. Call every frame while on.
        void Unhurt(bool on);
        /// Ends both.
        void Unprotected() { Unnoticed(false), Unhurt(false); }

        /// Moves the character to another place outdoors. The game then loads it, which takes a while.
        void Teleport(std::uint32_t world, const Vec3& to, double heading);
        /// Whether that is still going on.
        bool Arriving() const;

    private:
        void SetRate(double rate);
        const ModSettings& settings;
        bool moving = false, wasRunning = true, sprinting = false, unseen = false, unhurt = false;
        double rate = 1;
        Stopwatch sinceRate, sinceTeleport, sinceFight;
        std::uint32_t destination = 0;
    };
}

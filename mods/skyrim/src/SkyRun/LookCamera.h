#pragma once

#include "Core/LookAround.h"
#include "Overlay.h"
#include "Settings.h"

namespace SkyRun
{
    /// The camera behind the character on autopilot. Without this it would be the camera that turns the character. It is the
    /// game's own third-person camera, let loose from the character and aimed by the compass. In first person it only says so.
    class LookCamera
    {
    public:
        LookCamera(const ModSettings& settings, Overlay& overlay) : settings(settings), overlay(overlay) {}
        static void Install();

        /// Call every frame in which the autopilot steers, after turning the character.
        void Update(double elapsed);
        /// Call every frame before Update: gives the camera back once the autopilot stops steering.
        void Tick();
        /// Straight back to the normal camera, as before a teleport.
        void Stop();
        /// The user has moved the mouse or the stick.
        void UserLooked() { sinceUser.Restart(); }

    private:
        void Log(const std::string& state);
        const ModSettings& settings;
        Overlay& overlay;
        LookAround look{ std::random_device()() };
        Stopwatch sinceUser;
        bool used = false, writing = false, told = false;
        double body = 0; // the character's heading in the last frame
        std::string logged;
    };
}

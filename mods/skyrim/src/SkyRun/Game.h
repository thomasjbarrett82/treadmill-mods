#pragma once

#include <vector>

#include "Core/LookAround.h"
#include "Core/NavMap.h"

namespace SkyRun
{
    /// What the mod asks of the game itself. Only for the game's own thread.
    namespace Game
    {
        inline Vec3 V(const RE::NiPoint3& p) { return { p.x, p.y, p.z }; }
        inline RE::NiPoint3 Ni(const Vec3& p) { return { p.x, p.y, p.z }; }

        inline RE::PlayerCharacter* Me() { return RE::PlayerCharacter::GetSingleton(); }
        inline Vec3 Position() { return V(Me()->GetPosition()); }
        /// In degrees.
        inline double Heading() { return Angle::Deg(Me()->data.angle.z); }
        /// The player's outdoor world, or null indoors.
        RE::TESWorldSpace* World();
        /// Its name in the plugins, or an empty one indoors.
        WorldId WorldName();
        inline bool InTamriel() { auto w = World(); return w && w->GetFormID() == Tamriel; }
        /// The active plugins, in load order.
        std::vector<std::filesystem::path> Plugins();

        /// On foot, in control, and not busy with something else.
        bool CanMove();
        bool Paused();

        /// The height of the ground here, from up to 4 m above to 8 m below, or none.
        std::optional<float> Ground(const Vec3& at);
        /// The slope over the next 20 m in percent, or none if the ground there makes no sense.
        std::optional<double> SlopeAhead();
        /// Whether nothing blocks the view. Only as far as the game has loaded the land in full.
        bool InView(const Vec3& eye, const Sight& sight);
        inline Vec3 Eye() { return Position() + Vec3{ 0, 0, 115 }; }
    }

    /// The weather and the time of day.
    namespace Sky
    {
        /// What the menu shows. The first gives the weather back to the game.
        std::vector<std::string> Weathers();
        const std::string& Weather();
        void SetWeather(const std::string& title);
        int Hour();
        /// The clock runs on from there.
        void SetHour(int hour);
    }
}

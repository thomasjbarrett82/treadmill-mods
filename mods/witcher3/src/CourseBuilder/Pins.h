#pragma once

#include "Core/Bundle.h"
#include "Core/Places.h"
#include "GameText.h"

namespace WitcherRun
{
    /// Something on the game's own map.
    struct Pin
    {
        std::string tag, type;
        Vec3 at;            // where fast travel arrives, or the thing itself
        double heading = 0; // of someone who arrives there

        /// From one of the game's .w2em files. Empty if it makes no sense.
        static std::vector<Pin> Read(const Bytes& file);
        /// The signposts and harbours of a land, which are the places that the mod asks the running game for.
        static std::vector<Place> Places(const std::filesystem::path& game, const std::string& world, const GameText& texts);
    };
}

#pragma once

#include <cstdint>
#include <unordered_map>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// The texts of the game in one language, from a .w3strings file as of version 5.0.
    class GameText
    {
    public:
        GameText() = default;
        /// data: the whole file. Without any texts if it makes no sense.
        explicit GameText(std::string data);
        static GameText Load(const std::filesystem::path& game, const std::string& language);
        /// None if there is no such text.
        std::optional<std::string> Find(std::string_view key) const;
        /// As in the game's own list of texts.
        static std::uint32_t Hash(std::string_view key);

    private:
        struct Entry { std::uint32_t at, length; };
        std::string data;
        size_t texts = 0;             // where they begin
        std::uint32_t secret = 0;     // differs by language
        std::unordered_map<std::uint32_t, Entry> entries; // by id
        std::unordered_map<std::uint32_t, std::uint32_t> ids; // by the hash of the key
    };
}

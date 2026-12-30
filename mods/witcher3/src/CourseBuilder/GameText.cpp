#include "GameText.h"

#include <cstring>

namespace WitcherRun
{
    // Every language has its own secret number, but the ids are the same. This is the id of the word for a crossroads.
    static constexpr std::string_view KnownKey = "map_location_crossroads";
    static constexpr std::uint32_t KnownId = 1071192;

    std::uint32_t GameText::Hash(std::string_view key)
    {
        std::uint32_t hash = 0;
        for (unsigned char c : key) hash = hash * 31 + c;
        return hash;
    }

    GameText::GameText(std::string all) : data(std::move(all))
    {
        size_t at = 10;
        bool good = data.starts_with("RTSW");
        auto byte = [&]() -> std::uint32_t {
            if (at >= data.size()) { good = false; return 0; }
            return static_cast<unsigned char>(data[at++]);
        };
        // 6 bits in the first byte and 7 in the others.
        auto count = [&] {
            std::uint32_t b = byte(), value = b & 0x3F;
            bool more = b & 0x40;
            for (int shift = 6; more && good && shift < 32; shift += 7) b = byte(), value |= (b & 0x7F) << shift, more = b & 0x80;
            return value;
        };
        auto number = [&] {
            std::uint32_t value = 0;
            if (at + 4 > data.size()) { good = false; return value; }
            std::memcpy(&value, data.data() + at, 4);
            at += 4;
            return value;
        };
        for (auto left = count(); left > 0 && good; left--)
        {
            auto id = number(), from = number(), length = number();
            entries[id] = { from, length };
        }
        for (auto left = count(); left > 0 && good; left--)
        {
            auto hash = number(), id = number();
            ids[hash] = id;
        }
        count();
        texts = at;
        auto known = ids.find(Hash(KnownKey));
        if (good && known != ids.end()) secret = known->second ^ KnownId;
        else ids.clear();
    }

    GameText GameText::Load(const std::filesystem::path& game, const std::string& language)
    {
        return GameText(Files::Read(game / "content" / "content0" / Text::Wide(language + ".w3strings")).value_or(""));
    }

    std::optional<std::string> GameText::Find(std::string_view key) const
    {
        auto id = ids.find(Hash(Text::Lower(key)));
        if (id == ids.end()) return std::nullopt;
        auto entry = entries.find(id->second);
        if (entry == entries.end()) return std::nullopt;
        auto [at, length] = entry->second;
        if (length == 0 || length > 1000 || texts + at + size_t(length) > data.size()) return std::nullopt;
        std::string text = data.substr(texts + at, length);
        std::uint32_t turning = secret >> 8 & 0xFFFF;
        for (char& c : text)
        {
            c = char(c ^ ((length + 1) * turning & 0xFF));
            turning = (turning << 1 | turning >> 15) & 0xFFFF;
        }
        return text;
    }
}

#include "Core/DrawnMap.h"

#include <array>
#include <charconv>

#include <zlib.h>

namespace WitcherRun
{
    // The file ends with a list of names, a list of pictures, and this many bytes about them.
    static constexpr size_t Ending = 32, EntrySize = 52, Page = 4096;
    static constexpr std::uint32_t Largest = 16u << 20; // bytes: no tile is nearly as large

    template <class T> static T At(const Bytes& data, size_t at)
    {
        T value{};
        if (at + sizeof value <= data.size()) std::memcpy(&value, data.data() + at, sizeof value);
        return value;
    }

    DrawnMap::DrawnMap(const std::filesystem::path& game, const Land& land) : stream(game / "content" / "content0" / "texture.cache", std::ios::binary)
    {
        auto read = [&](std::uint64_t at, size_t length) {
            Bytes data(length);
            stream.seekg(std::streamoff(at));
            return stream.read(reinterpret_cast<char*>(data.data()), std::streamsize(length)) ? data : Bytes{};
        };
        stream.seekg(0, std::ios::end);
        if (!stream || stream.tellg() < std::streamoff(Ending)) return;
        auto end = std::uint64_t(stream.tellg()) - Ending;
        auto about = read(end, Ending);
        if (about.size() < Ending || std::memcmp(about.data() + 24, "HCXT", 4) != 0) return;
        size_t count = At<std::uint32_t>(about, 12), names = At<std::uint32_t>(about, 16);
        if (count > 1'000'000 || names > (256u << 20) || count * EntrySize + names > end) return;
        auto data = read(end - count * EntrySize - names, names + count * EntrySize);

        // Such as levels\novigrad\ and gameplay\gui_new\minimaps\novigrad\tile20x31.jpg.
        auto levels = land.folder.find("levels\\");
        auto folder = std::string(land.folder.substr(0, levels)) + "gameplay\\gui_new\\minimaps\\" + std::string(land.name) + "\\tile";
        for (size_t at = names; at + EntrySize <= data.size(); at += EntrySize)
        {
            size_t from = At<std::uint32_t>(data, at + 4), to = from;
            while (to < names && data[to]) to++;
            if (from >= names || to - from > 300) continue;
            auto name = Text::Lower(std::string_view(reinterpret_cast<const char*>(data.data()) + from, to - from));
            if (!name.starts_with(folder)) continue;
            int x = -1, y = -1;
            auto last = name.data() + name.size();
            auto [middle, error] = std::from_chars(name.data() + folder.size(), last, x);
            if (error != std::errc() || middle == last || *middle != 'x' || std::from_chars(middle + 1, last, y).ec != std::errc()) continue;
            int kind = At<std::uint16_t>(data, at + 48) & 0xFF; // 7: without alpha, 8: with
            Entry e{ At<std::uint32_t>(data, at + 8), At<std::uint32_t>(data, at + 12), At<std::uint16_t>(data, at + 24), At<std::uint16_t>(data, at + 26), kind == 8 };
            if (kind != 7 && kind != 8) continue;
            if (x >= 0 && y >= 0 && x < land.tiles && y < land.tiles && e.packed <= Largest) entries[{ x, y }] = e;
        }
    }

    std::vector<std::pair<int, int>> DrawnMap::Tiles() const
    {
        std::vector<std::pair<int, int>> tiles;
        for (auto& [at, entry] : entries) tiles.push_back(at);
        return tiles;
    }

    std::optional<DrawnTile> DrawnMap::Tile(int x, int y)
    {
        auto found = entries.find({ x, y });
        if (found == entries.end()) return std::nullopt;
        auto& e = found->second;
        Bytes packed(e.packed);
        {
            std::scoped_lock hold(lock);
            stream.clear();
            stream.seekg(std::streamoff(std::uint64_t(e.page) * Page));
            if (!stream.read(reinterpret_cast<char*>(packed.data()), std::streamsize(packed.size()))) return std::nullopt;
        }
        // The largest size comes first: how long it is, packed and unpacked, a number, and itself.
        auto length = At<std::uint32_t>(packed, 0), whole = At<std::uint32_t>(packed, 4);
        if (packed.size() < 9 || length > packed.size() - 9 || whole > Largest) return std::nullopt;
        Bytes data(whole);
        uLongf got = whole;
        if (uncompress(data.data(), &got, packed.data() + 9, length) != Z_OK || got != whole) return std::nullopt;
        return Unpack(data, e.width, e.height, e.alpha);
    }

    std::optional<DrawnTile> DrawnMap::Unpack(const Bytes& data, int width, int height, bool alpha)
    {
        size_t block = alpha ? 16 : 8;
        if (width < 4 || height < 4 || width > 4096 || height > 4096 || width % 4 || height % 4 || data.size() < size_t(width) * height / 16 * block) return std::nullopt;
        DrawnTile image{ width, height, std::string(size_t(width) * height * 3, '\0') };
        size_t at = 0;
        for (int by = 0; by < height; by += 4)
            for (int bx = 0; bx < width; bx += 4, at += block)
            {
                size_t from = at + block - 8;
                std::uint16_t a = At<std::uint16_t>(data, from), b = At<std::uint16_t>(data, from + 2);
                auto which = At<std::uint32_t>(data, from + 4);
                auto colour = [](int c) { return std::array{ (c >> 11) * 255 / 31, (c >> 5 & 63) * 255 / 63, (c & 31) * 255 / 31 }; };
                std::array<std::array<int, 3>, 4> colours{ colour(a), colour(b) };
                for (size_t k = 0; k < 3; k++)
                {
                    int p = colours[0][k], q = colours[1][k];
                    bool four = alpha || a > b;
                    colours[2][k] = four ? (2 * p + q) / 3 : (p + q) / 2;
                    colours[3][k] = four ? (p + 2 * q) / 3 : 0;
                }
                for (int i = 0; i < 16; i++)
                    for (size_t k = 0; k < 3; k++) image.rgb[(size_t(by + i / 4) * width + bx + i % 4) * 3 + k] = char(colours[which >> (2 * i) & 3][k]);
            }
        return image;
    }
}

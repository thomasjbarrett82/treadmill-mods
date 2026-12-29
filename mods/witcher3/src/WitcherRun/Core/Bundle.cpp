#include "Core/Bundle.h"

#include <algorithm>
#include <cstring>

#include <zlib.h>

namespace WitcherRun
{
    static constexpr size_t Header = 0x20, EntrySize = 0x130, NameSize = 0x100;
    static constexpr std::uint32_t Largest = 256u << 20; // no file that we read is nearly as large

    Bundle::Bundle(const std::filesystem::path& file, std::string_view beginning) : stream(file, std::ios::binary)
    {
        char header[Header];
        if (!stream.read(header, Header) || std::memcmp(header, "POTATO70", 8) != 0) return;
        std::uint32_t size;
        std::memcpy(&size, header + 16, 4);
        if (size > Largest) return;
        Bytes all(size);
        if (!stream.read(reinterpret_cast<char*>(all.data()), size)) return;
        for (size_t at = 0; at + EntrySize <= all.size(); at += EntrySize)
        {
            auto text = reinterpret_cast<const char*>(all.data() + at);
            std::string name(text, strnlen(text, NameSize));
            std::ranges::transform(name, name.begin(), [](char c) { return c >= 'A' && c <= 'Z' ? char(c + 32) : c; });
            if (!name.starts_with(beginning)) continue;
            Entry e;
            std::memcpy(&e.at, all.data() + at + 0x110, 8);
            std::memcpy(&e.size, all.data() + at + 0x118, 4);
            std::memcpy(&e.packed, all.data() + at + 0x11C, 4);
            std::memcpy(&e.compression, all.data() + at + 0x124, 4);
            entries.emplace(std::move(name), e);
        }
    }

    std::vector<std::string> Bundle::Names() const
    {
        std::vector<std::string> names;
        for (auto& [name, entry] : entries) names.push_back(name);
        std::ranges::sort(names);
        return names;
    }

    Bytes Bundle::Read(const std::string& name)
    {
        auto found = entries.find(name);
        if (found == entries.end()) return {};
        auto& e = found->second;
        if (e.size > Largest || e.packed > Largest || e.compression > 1) return {};
        Bytes packed(e.packed);
        stream.clear();
        stream.seekg(std::streamoff(e.at));
        if (!stream.read(reinterpret_cast<char*>(packed.data()), std::streamsize(packed.size()))) return {};
        if (e.compression == 0) return packed;
        Bytes plain(e.size);
        uLongf length = e.size;
        return uncompress(plain.data(), &length, packed.data(), uLong(packed.size())) == Z_OK && length == e.size ? plain : Bytes{};
    }
}

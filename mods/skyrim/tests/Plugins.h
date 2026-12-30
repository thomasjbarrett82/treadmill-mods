#pragma once

#include <cstdint>
#include <functional>
#include <string>
#include <vector>

#include <zlib.h>

// --- made-up plugins -----------------------------------------------------------------

template <class T>
inline std::string Raw(T value) { return { reinterpret_cast<char*>(&value), sizeof value }; }
inline std::string Sub(const char* type, const std::string& data) { return type + Raw(std::uint16_t(data.size())) + data; }
inline std::string Record(const char* type, std::uint32_t flags, std::uint32_t id, const std::string& data) { return type + Raw(std::uint32_t(data.size())) + Raw(flags) + Raw(id) + Raw(0ull) + data; }
inline std::string Group(std::uint32_t label, std::uint32_t type, const std::string& data) { return "GRUP" + Raw(std::uint32_t(data.size() + 24)) + Raw(label) + Raw(type) + Raw(0ull) + data; }

struct Grid
{
    /// A square floor of n by n tiles of 100 units, two triangles each, at x0.
    int n;
    float x0;
    std::function<int(int, int)> flags = [](int, int) { return 0; }; // -1 = a hole
    std::uint32_t left = 0, right = 0;                               // the meshes on either side

    std::string Data(std::uint32_t world) const
    {
        std::string corners, triangles, links;
        std::uint32_t linkCount = 0;
        for (int y = 0; y <= n; y++)
            for (int x = 0; x <= n; x++) corners += Raw(x0 + x * 100.f) + Raw(y * 100.f) + Raw(0.f);
        auto tile = [&](int x, int y, int half) { return x < 0 || y < 0 || x >= n || y >= n || flags(x, y) < 0 ? -1 : (y * n + x) * 2 + half; };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                auto c = [&](int dx, int dy) { return std::uint16_t((y + dy) * (n + 1) + x + dx); };
                int flag = std::max(flags(x, y), 0);
                bool hole = flags(x, y) < 0;
                int lower[3] = { tile(x, y - 1, 1), tile(x + 1, y, 1), tile(x, y, 1) }, upper[3] = { tile(x, y, 0), tile(x, y + 1, 0), tile(x - 1, y, 0) };
                int lowerFlags = flag, upperFlags = flag;
                if (x == n - 1 && right) lower[1] = int(linkCount++), lowerFlags |= 2, links += Raw(0u) + Raw(right) + Raw(std::int16_t(y * n * 2 + 1));
                if (x == 0 && left) upper[2] = int(linkCount++), upperFlags |= 4, links += Raw(0u) + Raw(left) + Raw(std::int16_t((y * n + n - 1) * 2));
                // Lower: (0,0) (1,0) (1,1). Upper: (0,0)-(1,1) (1,1)-(0,1) (0,1)-(0,0).
                triangles += Raw(c(0, 0)) + Raw(c(1, 0)) + Raw(c(1, 1));
                for (int s : lower) triangles += Raw(std::int16_t(hole ? -1 : s));
                triangles += Raw(std::uint16_t(hole ? 0 : lowerFlags)) + Raw(std::uint16_t(0));
                triangles += Raw(c(0, 0)) + Raw(c(1, 1)) + Raw(c(0, 1));
                for (int s : upper) triangles += Raw(std::int16_t(hole ? -1 : s));
                triangles += Raw(std::uint16_t(hole ? 0 : upperFlags)) + Raw(std::uint16_t(0));
            }
        return Raw(12u) + Raw(0u) + Raw(world) + Raw(0u) + Raw(std::uint32_t((n + 1) * (n + 1))) + corners + Raw(std::uint32_t(n * n * 2)) + triangles + Raw(linkCount) + links;
    }

    std::string Navm(std::uint32_t id, std::uint32_t world, bool compressed) const
    {
        std::string data = Data(world), sub = "XXXX" + Raw(std::uint16_t(4)) + Raw(std::uint32_t(data.size())) + "NVNM" + Raw(std::uint16_t(0)) + data;
        if (!compressed) return Record("NAVM", 0, id, sub);
        uLongf size = compressBound(uLong(sub.size()));
        std::string packed(size, '\0');
        compress(reinterpret_cast<Bytef*>(packed.data()), &size, reinterpret_cast<const Bytef*>(sub.data()), uLong(sub.size()));
        return Record("NAVM", 0x40000, id, Raw(std::uint32_t(sub.size())) + packed.substr(0, size));
    }
};

inline std::string Plugin(const std::vector<std::string>& masters, std::uint32_t world, const std::string& contents)
{
    std::string header;
    for (auto& m : masters) header += Sub("MAST", m + '\0') + Sub("DATA", Raw(0ull));
    auto label = [](const char* text) { return *reinterpret_cast<const std::uint32_t*>(text); };
    return Record("TES4", 0, 0, header) + Group(label("STAT"), 0, Record("STAT", 0, 1, "")) + Group(label("WRLD"), 0, Record("WRLD", 0, world, "") + Group(world, 1, Group(0, 4, contents)));
}

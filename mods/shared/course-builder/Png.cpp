#include "Png.h"

#include <cstdint>

#include <zlib.h>

namespace CourseBuilder
{
    std::string Png(const Image& image)
    {
        auto& [width, height, rgb] = image;
        auto big = [](std::uint32_t n) { return std::string{ char(n >> 24), char(n >> 16), char(n >> 8), char(n) }; };
        std::string file = "\x89PNG\r\n\x1a\n";
        auto chunk = [&](const std::string& kind, const std::string& data) {
            auto all = kind + data;
            file += big(std::uint32_t(data.size())) + all + big(std::uint32_t(crc32(0, reinterpret_cast<const Bytef*>(all.data()), uInt(all.size()))));
        };
        chunk("IHDR", big(std::uint32_t(width)) + big(std::uint32_t(height)) + std::string("\x08\x02\0\0\0", 5));
        // Each line as the differences from the point to the left, which packs better.
        size_t across = size_t(width) * 3;
        std::string lines;
        lines.reserve((across + 1) * height);
        for (size_t y = 0; y < size_t(height); y++)
        {
            lines += '\x01';
            for (size_t x = 0; x < across; x++) lines += char(rgb[y * across + x] - (x < 3 ? 0 : rgb[y * across + x - 3]));
        }
        uLongf length = compressBound(uLong(lines.size()));
        std::string packed(length, '\0');
        compress2(reinterpret_cast<Bytef*>(packed.data()), &length, reinterpret_cast<const Bytef*>(lines.data()), uLong(lines.size()), 3);
        packed.resize(length);
        chunk("IDAT", packed);
        chunk("IEND", "");
        return file;
    }
}

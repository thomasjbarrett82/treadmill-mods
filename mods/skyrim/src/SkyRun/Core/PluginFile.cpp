#include "Core/PluginFile.h"

#include <Windows.h>
#include <zlib.h>

namespace SkyRun
{
    Mapped::Mapped(const std::filesystem::path& path)
    {
        file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        LARGE_INTEGER length{};
        if (file == INVALID_HANDLE_VALUE || !GetFileSizeEx(file, &length)) return;
        mapping = CreateFileMappingW(file, nullptr, PAGE_READONLY, 0, 0, nullptr);
        if (mapping) view = MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, 0);
        if (view) bytes = { static_cast<const std::uint8_t*>(view), size_t(length.QuadPart) };
    }

    Mapped::~Mapped()
    {
        if (view) UnmapViewOfFile(view);
        if (mapping) CloseHandle(mapping);
        if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
    }

    Bytes Unpacked(std::uint32_t flags, Bytes contents, std::vector<std::uint8_t>& plain)
    {
        if (!(flags & 0x40000)) return contents;
        uLongf size = contents.Get<std::uint32_t>(0);
        if (size > 64 << 20) throw Damaged();
        plain.resize(size);
        if (uncompress(plain.data(), &size, contents.data + 4, uLong(contents.size - 4)) != Z_OK) throw Damaged();
        return { plain.data(), size };
    }

    std::vector<std::string> Owners(Bytes file, const std::filesystem::path& path)
    {
        std::vector<std::string> owners;
        Subrecords(file.Part(24, file.Get<std::uint32_t>(4)), [&](Bytes type, Bytes text) {
            if (type.Is(0, "MAST")) owners.push_back(Text::Lower(std::string(reinterpret_cast<const char*>(text.data), strnlen(reinterpret_cast<const char*>(text.data), text.size))));
        });
        owners.push_back(Text::Lower(Text::Utf8(path.filename())));
        return owners;
    }
}

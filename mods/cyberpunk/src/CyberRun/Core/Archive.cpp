#include "Core/Archive.h"

#include <fstream>
#include <memory>

#include <Windows.h>

namespace CyberRun
{
    static constexpr std::uint32_t ArchiveMark = 0x52414452, PackedMark = 0x4B52414B, ResourceMark = 0x57325243; // RDAR, KARK, CR2W
    static constexpr std::uint32_t Largest = 512u << 20; // no file we want is anywhere near this

    std::uint32_t Bytes::Count()
    {
        std::uint8_t b = Take<std::uint8_t>();
        std::uint32_t value = b & 0x3F;
        bool more = b & 0x40;
        for (int shift = 6; more && shift < 32 && !broken; shift += 7)
        {
            b = Take<std::uint8_t>();
            value |= std::uint32_t(b & 0x7F) << shift;
            more = b & 0x80;
        }
        return value;
    }

    Bytes Bytes::Part(size_t size)
    {
        if (size > Left()) broken = true, size = Left();
        Bytes part(data.subspan(at, size));
        at += size;
        return part;
    }

    std::string Bytes::TextAt(size_t offset) const
    {
        std::string text;
        for (; offset < data.size() && data[offset]; offset++) text += char(data[offset]);
        return text;
    }

    // --- archives ------------------------------------------------------------------------

    std::uint64_t Archives::Hash(std::string_view path)
    {
        std::uint64_t hash = 0xCBF29CE484222325;
        for (char c : Text::Lower(path)) hash = (hash ^ std::uint8_t(c == '/' ? '\\' : c)) * 0x100000001B3;
        return hash;
    }

    std::optional<std::vector<std::uint8_t>> Archives::Read(std::string_view path) const
    {
        auto parts = Find(path, false);
        return parts.empty() ? std::nullopt : std::optional(std::move(parts.front()));
    }

    std::vector<std::vector<std::uint8_t>> Archives::ReadAll(std::string_view path) const { return Find(path, true); }

    std::vector<std::vector<std::uint8_t>> Archives::Find(std::string_view path, bool all) const
    {
        auto hash = Hash(path);
        for (auto part : { "ep1", "content" })
        {
            std::error_code error;
            for (std::filesystem::directory_iterator it(game / "archive" / "pc" / part, error), end; !error && it != end; it.increment(error))
                if (it->path().extension() == ".archive")
                    if (auto parts = ReadFrom(it->path(), hash, all); !parts.empty()) return parts;
        }
        return {};
    }

    static std::optional<std::vector<std::uint8_t>> Piece(std::ifstream& file, std::uint64_t at, std::uint32_t size)
    {
        if (size > Largest) return std::nullopt;
        std::vector<std::uint8_t> data(size);
        file.seekg(std::streamoff(at));
        file.read(reinterpret_cast<char*>(data.data()), size);
        return file && file.gcount() == std::streamsize(size) ? std::optional(std::move(data)) : std::nullopt;
    }

    std::vector<std::vector<std::uint8_t>> Archives::ReadFrom(const std::filesystem::path& archive, std::uint64_t hash, bool all) const
    {
        std::ifstream file(archive, std::ios::binary);
        auto head = Piece(file, 0, 20);
        if (!head) return {};
        Bytes header(*head);
        if (header.Take<std::uint32_t>() != ArchiveMark) return {};
        header.Take<std::uint32_t>(); // the version
        auto place = header.Take<std::uint64_t>();
        auto indexData = Piece(file, place, header.Take<std::uint32_t>());
        if (!indexData) return {};

        Bytes index(*indexData);
        index.Go(16); // the index's own place and checksum
        size_t files = index.Take<std::uint32_t>(), segments = index.Take<std::uint32_t>();
        constexpr size_t Begin = 28, FileSize = 56, SegmentSize = 16;
        for (size_t i = 0; i < files && !index.Broken(); i++)
        {
            index.Go(Begin + i * FileSize);
            if (index.Take<std::uint64_t>() != hash) continue;
            index.Go(Begin + i * FileSize + 20);
            size_t first = index.Take<std::uint32_t>(), end = index.Take<std::uint32_t>();
            std::vector<std::vector<std::uint8_t>> parts;
            for (size_t s = first; s < (all ? end : first + 1); s++)
            {
                if (s >= segments) return {};
                index.Go(Begin + files * FileSize + s * SegmentSize);
                auto at = index.Take<std::uint64_t>();
                auto packed = index.Take<std::uint32_t>(), size = index.Take<std::uint32_t>();
                if (index.Broken()) return {};
                auto data = Piece(file, at, packed);
                if (data && packed != size) data = Unpack(*data);
                if (!data) return {};
                parts.push_back(std::move(*data));
            }
            return parts;
        }
        return {};
    }

    std::optional<std::vector<std::uint8_t>> Archives::Unpack(std::span<const std::uint8_t> packed) const
    {
        Bytes data(packed);
        if (data.Take<std::uint32_t>() != PackedMark) return std::nullopt;
        auto size = data.Take<std::uint32_t>();
        if (data.Broken() || size > Largest) return std::nullopt;

        constexpr auto Library = L"oo2ext_7_win64.dll"; // in the game it is there already
        HMODULE library = GetModuleHandleW(Library);
        if (!library) library = LoadLibraryW((game / "bin" / "x64" / Library).c_str());
        using Decompress = std::int64_t(const void* from, std::int64_t fromSize, void* to, std::int64_t toSize, int fuzzSafe, int checkCrc, int verbosity,
            void* base, std::int64_t baseSize, void* callback, void* callbackData, void* memory, std::int64_t memorySize, int phase);
        auto decompress = library ? reinterpret_cast<Decompress*>(GetProcAddress(library, "OodleLZ_Decompress")) : nullptr;
        using MemoryNeeded = std::int64_t(int compressor, std::int64_t size);
        auto memoryNeeded = library ? reinterpret_cast<MemoryNeeded*>(GetProcAddress(library, "OodleLZDecoder_MemorySizeNeeded")) : nullptr;
        if (!decompress || !memoryNeeded) return std::nullopt;
        // Oodle must get its working memory from us: the game stops itself if Oodle allocates any.
        auto memorySize = memoryNeeded(-1, -1); // enough for every compressor and size
        if (memorySize <= 0 || memorySize > Largest) return std::nullopt;
        auto memory = std::make_unique_for_overwrite<std::uint8_t[]>(size_t(memorySize));
        std::vector<std::uint8_t> result(size);
        auto done = decompress(packed.data() + 8, std::int64_t(packed.size() - 8), result.data(), size, 1, 0, 0, nullptr, 0, nullptr, nullptr,
            memory.get(), memorySize, 3);
        return done == size ? std::optional(std::move(result)) : std::nullopt;
    }

    // --- resources -----------------------------------------------------------------------

    std::optional<Resource> Resource::Open(std::span<const std::uint8_t> file)
    {
        // The mark, 36 bytes, then ten tables of place, count and checksum: 0 = texts, 1 = names, 4 = objects.
        Bytes data(file);
        if (data.Take<std::uint32_t>() != ResourceMark) return std::nullopt;
        struct Table { std::uint32_t at, count, crc; };
        data.Go(40);
        Table tables[10];
        for (auto& t : tables) t = data.Take<Table>();
        if (data.Broken() || tables[4].count == 0) return std::nullopt;

        Resource resource;
        data.Go(tables[1].at);
        for (std::uint32_t i = 0; i < tables[1].count && !data.Broken(); i++)
        {
            auto text = data.Take<std::uint32_t>();
            data.Take<std::uint32_t>(); // its hash
            resource.names.push_back(data.TextAt(size_t(tables[0].at) + text));
        }
        for (std::uint32_t i = 0; i < tables[4].count; i++)
        {
            data.Go(size_t(tables[4].at) + size_t(i) * 24);
            auto type = data.Take<std::uint16_t>();
            data.Go(size_t(tables[4].at) + size_t(i) * 24 + 8);
            size_t size = data.Take<std::uint32_t>(), at = data.Take<std::uint32_t>();
            if (data.Broken() || at > file.size() || size > file.size() - at) return std::nullopt;
            // The names stay where they are when this moves.
            resource.objects.push_back({ resource.Name(type), file.subspan(at, size) });
        }
        return resource;
    }
}

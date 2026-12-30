#pragma once

#include <cstdint>
#include <cstring>
#include <vector>

#include "Core/Basics.h"

namespace SkyRun
{
    /// Thrown when a file ends too early or makes no sense.
    struct Damaged {};

    /// Part of a file. Reading past its end throws.
    struct Bytes
    {
        const std::uint8_t* data = nullptr;
        size_t size = 0;

        Bytes Part(size_t from, size_t count) const
        {
            if (from > size || count > size - from) throw Damaged();
            return { data + from, count };
        }
        template <class T>
        T Get(size_t at) const
        {
            T value;
            std::memcpy(&value, Part(at, sizeof(T)).data, sizeof(T));
            return value;
        }
        bool Is(size_t at, const char (&type)[5]) const { return std::memcmp(Part(at, 4).data, type, 4) == 0; }
    };

    /// A whole file, or nothing if it cannot be read.
    class Mapped
    {
    public:
        explicit Mapped(const std::filesystem::path& path);
        ~Mapped();
        Mapped(const Mapped&) = delete;
        Bytes bytes;

    private:
        void *file, *mapping = nullptr, *view = nullptr;
    };

    /// Calls take(type, contents) for each subrecord.
    template <class F>
    void Subrecords(Bytes record, F take)
    {
        std::optional<std::uint32_t> longer; // the size of the next, when it does not fit in 16 bits
        for (size_t at = 0; at + 6 <= record.size;)
        {
            size_t count = longer ? *longer : record.Get<std::uint16_t>(at + 4);
            longer.reset();
            Bytes contents = record.Part(at + 6, count);
            if (record.Is(at, "XXXX")) longer = contents.Get<std::uint32_t>(0);
            else take(record.Part(at, 4), contents);
            at += 6 + count;
        }
    }

    /// The contents of a record with these flags, which may be compressed. plain: where they go then.
    Bytes Unpacked(std::uint32_t flags, Bytes contents, std::vector<std::uint8_t>& plain);

    /// Whose records a number in this plugin means, by its first byte: its masters and then itself, in lower case. file: begins with TES4.
    std::vector<std::string> Owners(Bytes file, const std::filesystem::path& path);
}

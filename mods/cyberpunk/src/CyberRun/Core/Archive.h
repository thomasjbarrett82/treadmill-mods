#pragma once

#include <cstdint>
#include <cstring>
#include <optional>
#include <span>
#include <vector>

#include "Core/Basics.h"

namespace CyberRun
{
    /// Reads numbers from a file in memory. Past the end it gives 0 and says so, as the files are not ours to trust.
    class Bytes
    {
    public:
        explicit Bytes(std::span<const std::uint8_t> data) : data(data) {}

        template <class T>
        T Take()
        {
            T value{};
            if (sizeof(T) > Left()) { broken = true, at = data.size(); return value; }
            std::memcpy(&value, data.data() + at, sizeof(T));
            at += sizeof(T);
            return value;
        }
        /// A number of 6 bits and then 7 at a time, as the game stores counts.
        std::uint32_t Count();
        Bytes Part(size_t size);
        void Go(size_t to) { if (to > data.size()) broken = true; at = std::min(to, data.size()); }
        std::string TextAt(size_t offset) const;
        size_t Left() const { return data.size() - at; }
        size_t At() const { return at; }
        bool Broken() const { return broken; }

    private:
        std::span<const std::uint8_t> data;
        size_t at = 0;
        bool broken = false;
    };

    /// Takes files out of the game's archives, which are only read.
    ///
    /// The format: "RDAR", the version, then the place and size of the index. That has counts, a list of files (the FNV-1a hash
    /// of the path, a time, and which segments are its own) and a list of segments (place, packed size, size). A packed segment
    /// is "KARK", its size and then Oodle data, which the game's own library unpacks.
    class Archives
    {
    public:
        /// game: the folder with "archive" and "bin" in it.
        explicit Archives(std::filesystem::path game) : game(std::move(game)) {}

        /// The main part of a file, or none. An expansion's version comes before the original.
        std::optional<std::vector<std::uint8_t>> Read(std::string_view path) const;
        /// The same, and then its other parts, which are the buffers that it numbers from 1. Empty if there is no such file.
        std::vector<std::vector<std::uint8_t>> ReadAll(std::string_view path) const;
        /// The hash that stands for a path.
        static std::uint64_t Hash(std::string_view path);

    private:
        std::vector<std::vector<std::uint8_t>> Find(std::string_view path, bool all) const;
        std::vector<std::vector<std::uint8_t>> ReadFrom(const std::filesystem::path& archive, std::uint64_t hash, bool all) const;
        std::optional<std::vector<std::uint8_t>> Unpack(std::span<const std::uint8_t> packed) const;
        std::filesystem::path game;
    };

    /// The objects in a resource file ("CR2W"): named properties, and then sometimes data without names.
    class Resource
    {
    public:
        Resource(Resource&&) = default; // no copies: the objects point into it
        /// None if it is not one.
        static std::optional<Resource> Open(std::span<const std::uint8_t> file);

        /// The first object, at its first property.
        Bytes Root() const { return Bytes(objects.front().data); }
        struct Object
        {
            std::string_view type;
            std::span<const std::uint8_t> data;
        };
        std::span<const Object> Objects() const { return objects; }
        /// Goes through an object's properties: each gets the name and the bytes of its value. Ends just after the object.
        template <class F>
        void Properties(Bytes& object, F each) const
        {
            object.Take<std::uint8_t>(); // always 0
            while (!object.Broken())
            {
                auto name = object.Take<std::uint16_t>();
                if (name == 0) return;
                object.Take<std::uint16_t>(); // the type
                auto size = object.Take<std::uint32_t>();
                if (size < 4) { object.Go(size_t(-1)); return; }
                Bytes value = object.Part(size - 4);
                each(Name(name), value);
            }
        }

    private:
        Resource() = default;
        std::string_view Name(std::uint16_t index) const { return index < names.size() ? std::string_view(names[index]) : ""; }
        std::vector<Object> objects;
        std::vector<std::string> names;
    };
}

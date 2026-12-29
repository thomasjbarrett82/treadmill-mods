#pragma once

#include <cstdint>
#include <filesystem>
#include <fstream>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace WitcherRun
{
    using Bytes = std::vector<std::uint8_t>;

    /// One of the game's .bundle files (as of version 5.0), which hold most of its data. Only read.
    class Bundle
    {
    public:
        /// Lists the files whose names begin with this. Empty if the bundle is not there or not as expected.
        Bundle(const std::filesystem::path& file, std::string_view beginning);
        /// The names, in lower case.
        std::vector<std::string> Names() const;
        /// Empty if it is not there or cannot be read.
        Bytes Read(const std::string& name);

    private:
        struct Entry
        {
            std::uint64_t at;
            std::uint32_t size, packed, compression;
        };
        std::ifstream stream;
        std::unordered_map<std::string, Entry> entries;
    };
}

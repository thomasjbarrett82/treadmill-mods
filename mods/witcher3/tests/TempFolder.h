#pragma once

#include <filesystem>
#include <format>
#include <random>

/// Gone again at the end. Its name has a space, as many real ones do.
struct TempFolder
{
    std::filesystem::path path = std::filesystem::temp_directory_path() / std::format("WitcherRun test {:08x}", std::random_device()());
    TempFolder() { std::filesystem::create_directories(path); }
    ~TempFolder() { std::error_code ignored; std::filesystem::remove_all(path, ignored); }
    std::filesystem::path operator/(const char* name) const { return path / name; }
};

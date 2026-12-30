#pragma once

#include <filesystem>
#include <vector>

namespace CourseBuilder
{
    /// The active plugins that exist, in the order in which the game loads them. list: its Plugins.txt, in which a star marks the active ones.
    std::vector<std::filesystem::path> LoadOrder(const std::filesystem::path& game, const std::filesystem::path& list);
}

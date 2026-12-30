#include "LoadOrder.h"

#include <set>

#include "Core/PluginFile.h"

namespace CourseBuilder
{
    using namespace SkyRun;

    static std::vector<std::string> Lines(const std::filesystem::path& file)
    {
        std::vector<std::string> lines;
        auto text = Files::Read(file).value_or("");
        for (size_t from = 0; from < text.size();)
        {
            size_t end = std::min(text.find('\n', from), text.size());
            lines.push_back(Text::Trim(text.substr(from, end - from)));
            from = end + 1;
        }
        return lines;
    }

    std::vector<std::filesystem::path> LoadOrder(const std::filesystem::path& game, const std::filesystem::path& list)
    {
        std::vector<std::filesystem::path> plugins;
        std::set<std::string> seen;
        auto add = [&](const std::string& name) {
            // Only a name, not a path.
            if (name.empty() || name.find_first_of("/\\:") != std::string::npos || !seen.insert(Text::Lower(name)).second) return;
            auto path = game / "Data" / Text::Wide(name);
            if (std::error_code error; std::filesystem::is_regular_file(path, error)) plugins.push_back(path);
        };
        for (auto own : { "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm" }) add(own);
        for (auto& line : Lines(game / "Skyrim.ccc")) add(line); // from the Creation Club
        auto first = plugins.size();
        for (auto& line : Lines(list))
            if (line.starts_with('*')) add(line.substr(1));
        std::ranges::stable_partition(plugins.begin() + std::ptrdiff_t(first), plugins.end(), [](const std::filesystem::path& path) {
            auto kind = Text::Lower(Text::Utf8(path.extension()));
            if (kind == ".esm" || kind == ".esl") return true;
            Mapped file(path);
            return file.bytes.size >= 24 && (file.bytes.Get<std::uint32_t>(8) & 1);
        });
        return plugins;
    }
}

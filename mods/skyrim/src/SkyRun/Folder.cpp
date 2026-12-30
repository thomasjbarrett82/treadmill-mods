#include "Settings.h"

// The course builder has its own version of this, as it does not have SKSE.
namespace SkyRun
{
    const std::filesystem::path& Folder::Mod()
    {
        static const auto folder = [] {
            // SKSE knows where this edition of the game keeps its files: its logs are in "SKSE" there.
            auto logs = SKSE::log::log_directory();
            return (logs ? logs->parent_path() : std::filesystem::temp_directory_path()) / "SkyRun";
        }();
        return folder;
    }

    void Folder::Error(std::string_view what)
    {
        Files::Append(File(Errors), std::format("{} {}\r\n", Text::Now(), what));
        SKSE::log::error("{}", what);
    }
}

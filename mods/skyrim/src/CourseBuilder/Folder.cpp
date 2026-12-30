#include "Settings.h"

#include <Windows.h>
#include <ShlObj.h>

// As the mod's own Folder.cpp, but without SKSE to say where the game keeps its files.
namespace SkyRun
{
    static std::filesystem::path& Chosen()
    {
        static std::filesystem::path folder;
        return folder;
    }

    void Folder::Use(std::filesystem::path folder) { Chosen() = std::move(folder); }

    const std::filesystem::path& Folder::Mod()
    {
        auto& folder = Chosen();
        if (!folder.empty()) return folder;
        PWSTR documents = nullptr;
        folder = (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Documents, 0, nullptr, &documents)) ? std::filesystem::path(documents) : std::filesystem::temp_directory_path()) / "My Games" / "Skyrim Special Edition" / "SkyRun";
        CoTaskMemFree(documents);
        return folder;
    }

    void Folder::Error(std::string_view what) { Files::Append(File(Errors), std::format("{} {}\r\n", Text::Now(), what)); }
}

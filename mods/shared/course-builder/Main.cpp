// The course builder: a small web server for this computer only, and a page in the browser.
#include <httplib.h>

#include <cstdio>
#include <random>

#include <Windows.h>
#include <shellapi.h>

#include "Api.h"
#include "Core/IniFile.h"

using namespace CourseBuilder;

static std::optional<std::string> WebFile(const std::string& name)
{
    auto found = FindResourceW(nullptr, Text::Wide(name).c_str(), RT_RCDATA);
    auto loaded = found ? LoadResource(nullptr, found) : nullptr;
    if (!loaded) return std::nullopt;
    return std::string(static_cast<const char*>(LockResource(loaded)), SizeofResource(nullptr, found));
}

static std::filesystem::path FindGame(const std::filesystem::path& said)
{
    std::vector<std::filesystem::path> places;
    if (!said.empty()) places.push_back(said);
    else
    {
        wchar_t set[32768];
        if (DWORD length = GetEnvironmentVariableW(TheProgram.variable, set, DWORD(std::size(set))); length > 0 && length < std::size(set)) places.emplace_back(set);
        places.emplace_back(TheProgram.usual);
    }
    for (auto& place : places)
        if (std::error_code error; std::filesystem::exists(place / TheProgram.proof, error)) return place;
    return {};
}

static int Fail(const std::string& why)
{
    std::printf("%s\n\nPress Enter to close.\n", why.c_str());
    std::getchar();
    return 1;
}

int wmain(int count, wchar_t** words)
{
    SetConsoleOutputCP(CP_UTF8);
    std::filesystem::path game;
    int port = 0;
    bool browser = true;
    auto documents = Folder::Mod().parent_path();
    for (int i = 1; i < count; i++)
    {
        std::wstring_view word = words[i];
        if (word == L"--no-browser") browser = false;
        else if (word == L"--game" && i + 1 < count) game = words[++i];
        else if (word == L"--folder" && i + 1 < count) Folder::Use(words[++i]);
        else if (word == L"--port" && i + 1 < count) port = _wtoi(words[++i]);
        else return Fail("Options: --game <the game's folder>  --folder <instead of the mod's in Documents>  --port <number>  --no-browser");
    }
    game = FindGame(game);
    if (game.empty()) return Fail(std::format("{} was not found. Start this with --game \"<its folder>\", or set {}.", TheProgram.game, Text::Utf8(std::wstring_view(TheProgram.variable))));

    auto opened = OpenGame(game, documents);
    SetConsoleTitleW(Text::Wide(opened.title).c_str());

    // Only read: the settings are the mod's.
    ModSettings settings;
    std::error_code error;
    if (std::filesystem::exists(Folder::File(Folder::Settings), error)) settings.Load();

    httplib::Server server;
    if (port > 0 ? !server.bind_to_port("127.0.0.1", port) : (port = server.bind_to_any_port("127.0.0.1")) <= 0) return Fail("Could not start: no free port.");
    std::random_device random;
    auto token = std::format("{:08x}{:08x}{:08x}{:08x}", random(), random(), random(), random());
    auto host = std::format("127.0.0.1:{}", port);
    auto folders = settings.CourseFolders();
    Library library(folders.front(), { folders.begin() + 1, folders.end() }, opened.indexed);
    Api api({ opened, token, host, WebFile }, settings, library);

    server.set_payload_max_length(4 << 20);
    server.set_pre_routing_handler([&](const httplib::Request& request, httplib::Response& response) {
        // The page's own files only, and never inside another page.
        response.set_header("Content-Security-Policy", "default-src 'self'; img-src 'self' blob: data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'");
        response.set_header("X-Content-Type-Options", "nosniff");
        response.set_header("Cache-Control", "no-store");
        if (request.method == "GET" || request.method == "POST") return httplib::Server::HandlerResponse::Unhandled;
        response.status = 405;
        return httplib::Server::HandlerResponse::Handled;
    });
    auto handle = [&](const httplib::Request& request, httplib::Response& response) {
        auto answer = api.Handle({ request.method, request.path, request.get_header_value("Host"), request.get_header_value("X-Token"), request.body });
        response.status = answer.status;
        response.set_content(std::move(answer.body), answer.type);
    };
    server.Get(".*", handle);
    server.Post(".*", handle);

    auto address = "http://" + host + "/";
    std::printf("%s\n\n  %s\n\nClose this window to quit. Save your course first.\n", opened.title.c_str(), address.c_str());
    if (browser) ShellExecuteW(nullptr, L"open", Text::Wide(address).c_str(), nullptr, nullptr, SW_SHOWNORMAL);
    return server.listen_after_bind() ? 0 : Fail("The server has stopped.");
}

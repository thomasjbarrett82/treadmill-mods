#include <Windows.h>

#include <tw3se/tw3se.hpp>

#include <string_view>

#include "Runner.h"

/// The way into the game: one function that the script calls in every frame.
namespace
{
    WitcherRun::WindowsInput input;
    /// Not deleted when the game quits: its threads have been ended by then, and waiting for them could hang.
    WitcherRun::Runner* runner = nullptr;

    std::filesystem::path GameFolder()
    {
        wchar_t program[MAX_PATH]{};
        GetModuleFileNameW(nullptr, program, MAX_PATH); // <game>\bin\x64_dx12\witcher3.exe
        return std::filesystem::path(program).parent_path().parent_path().parent_path();
    }

    /// Takes the state of the game as JSON, and replies with what to do. Returns 0 to raise the reply as an error in the script.
    int Tick(int count, const char* const* values, char* reply, uint32_t size, void*)
    {
        try
        {
            if (count != 1) throw std::runtime_error("the script and the plugin do not belong together");
            if (!runner) runner = new WitcherRun::Runner(input, GameFolder());
            auto orders = runner->Tick(values[0]);
            if (tw3se::api()->LuaReplyBytes(orders.data(), orders.size())) return 1;
            throw std::runtime_error("TW3SE did not take the answer");
        }
        catch (const std::exception& e)
        {
            // The script shows it and stops.
            WitcherRun::Folder::Error(std::string("Stopped: ") + e.what());
            snprintf(reply, size, "%s", e.what());
            return 0;
        }
    }
}

// 20: replies of any length.
TW3SE_PLUGIN("WitcherRun", "WitcherRun", 0x00010000, 20)

TW3SE_EXPORT int TW3SE_PluginLoad(const TW3SE_Interface* api)
{
    tw3se::init(api);
    return tw3se::register_lua_function("WitcherRun_Tick", Tick);
}

/// When the plugin is loaded again. The bridge notices by itself that we have gone, and puts the incline back.
TW3SE_EXPORT int TW3SE_PluginUnload()
{
    delete std::exchange(runner, nullptr);
    return 0;
}

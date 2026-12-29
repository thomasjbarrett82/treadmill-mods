#include <RED4ext/RED4ext.hpp>

#include <memory>
#include <string_view>

#include "Runner.h"

/// The way into the game: one function that the script calls in every frame.
namespace
{
    std::unique_ptr<CyberRun::WindowsInput> input;
    std::unique_ptr<CyberRun::Runner> runner;

    std::filesystem::path GameFolder()
    {
        wchar_t program[MAX_PATH]{};
        GetModuleFileNameW(nullptr, program, MAX_PATH); // <game>\bin\x64\Cyberpunk2077.exe
        return std::filesystem::path(program).parent_path().parent_path().parent_path();
    }

    std::string Tick(std::string_view state)
    {
        try
        {
            if (!runner)
            {
                input = std::make_unique<CyberRun::WindowsInput>();
                runner = std::make_unique<CyberRun::Runner>(*input, GameFolder());
            }
            return runner->Tick(state);
        }
        catch (const std::exception& e)
        {
            // The script shows it and stops.
            CyberRun::Folder::Error(std::string("Could not start: ") + e.what());
            return "";
        }
    }

    void OnTick(RED4ext::IScriptable*, RED4ext::CStackFrame* frame, RED4ext::CString* out, const RED4ext::rtti::IType*)
    {
        RED4ext::CString state;
        RED4ext::GetParameter(frame, &state);
        frame->code++; // the end of the parameters
        auto orders = Tick({ state.c_str(), state.Length() });
        if (out) *out = RED4ext::CString(orders.c_str());
    }

    void Register()
    {
        auto function = RED4ext::CGlobalFunction::Create("CyberRun_Tick", "CyberRun_Tick", &OnTick);
        function->flags = { .isNative = true, .isStatic = true };
        function->AddParam("String", "state");
        function->SetReturnType("String");
        RED4ext::CRTTISystem::Get()->RegisterFunction(function);
    }
}

RED4EXT_C_EXPORT bool RED4EXT_CALL Main(RED4ext::v1::PluginHandle, RED4ext::v1::EMainReason reason, const RED4ext::v1::Sdk*)
{
    if (reason == RED4ext::v1::EMainReason::Load) RED4ext::CRTTISystem::Get()->AddPostRegisterCallback(Register);
    else
    {
        // The bridge notices by itself that the game has gone, and puts the incline back.
        runner.reset();
        input.reset();
    }
    return true;
}

RED4EXT_C_EXPORT void RED4EXT_CALL Query(RED4ext::v1::PluginInfo* info)
{
    info->name = L"CyberRun";
    info->author = L"CyberRun";
    info->version = RED4EXT_V1_SEMVER(1, 0, 0);
    info->runtime = RED4EXT_V1_RUNTIME_VERSION_LATEST;
    info->sdk = RED4EXT_V1_SDK_VERSION_CURRENT;
}

RED4EXT_C_EXPORT uint32_t RED4EXT_CALL Supports() { return RED4EXT_API_VERSION_1; }

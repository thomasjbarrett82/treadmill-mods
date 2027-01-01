#include "Core/BridgeHost.h"

#include <Windows.h>

namespace WitcherRun
{
    static constexpr DWORD StillRaised = 4, SearchStopped = 3;          // the bridge's exit codes
    static constexpr int StepMs = 200;
    static constexpr double GoneS = 45;                                 // the bridge may take 30 s to let go of the treadmill
    static constexpr std::string_view ErrorMark = "Error: ", ProblemMark = "Bridge: ";

    std::wstring BridgeLaunch::Arguments(unsigned long gameId, bool findCode) const
    {
        std::error_code error;
        std::wstring text = std::format(L"--port {} --game {} --output \"{}\"", port, gameId, output.native());
        if (std::filesystem::exists(config, error)) text += std::format(L" --config \"{}\"", config.native());
        if (findCode) return text + L" --find-code";
        if (!activities.empty()) text += std::format(L" --activities \"{}\"", activities.native());
        if (simulate) text += L" --sim";
        if (log) text += L" --log";
        return text;
    }

    BridgeHost::BridgeHost(int port, std::function<BridgeLaunch()> launch, std::function<bool()> connected)
        : port(port), launch(std::move(launch)), connected(std::move(connected)), quit(CreateEventW(nullptr, TRUE, FALSE, nullptr))
    {
        thread = std::thread([this] { Run(); });
    }

    BridgeHost::~BridgeHost()
    {
        SetEvent(quit);
        thread.join();
        Forget();
        CloseHandle(quit);
    }

    // --- asked by the game ---------------------------------------------------------------

    void BridgeHost::Start()
    {
        std::lock_guard lock(gate);
        if (asked == Ask::Stop) asked = Ask::Restart; // so as not to forget the stop
        else if (asked == Ask::None) asked = Ask::Start;
    }
    void BridgeHost::Stop() { std::lock_guard lock(gate); asked = Ask::Stop; }
    void BridgeHost::Restart() { std::lock_guard lock(gate); asked = Ask::Restart; }
    void BridgeHost::FindCode() { std::lock_guard lock(gate); asked = Ask::FindCode; }

    std::string BridgeHost::Status() const
    {
        std::lock_guard lock(gate);
        return status.empty() ? "Bridge not running" : status;
    }

    std::optional<std::string> BridgeHost::TakeNotice()
    {
        std::lock_guard lock(gate);
        if (notices.empty()) return std::nullopt;
        auto text = std::move(notices.front());
        notices.pop();
        return text;
    }

    void BridgeHost::Say(std::string text) { std::lock_guard lock(gate); status = std::move(text); }
    void BridgeHost::Tell(std::string text) { std::lock_guard lock(gate); notices.push(std::move(text)); }
    BridgeHost::Ask BridgeHost::Asked() const { std::lock_guard lock(gate); return asked; }

    // --- the thread ----------------------------------------------------------------------

    bool BridgeHost::Quit(int ms) const { return WaitForSingleObject(quit, DWORD(ms)) == WAIT_OBJECT_0; }

    void BridgeHost::Run()
    {
        while (!Quit(StepMs))
        {
            try
            {
                Ask ask;
                {
                    std::lock_guard lock(gate);
                    ask = std::exchange(asked, Ask::None);
                }
                if (ask == Ask::Stop) { if (StopRunning() && !Status().starts_with(ProblemMark)) Say("Bridge stopped"); }
                else if (ask == Ask::Restart) { if (StopRunning()) Launch(); }
                else if (ask == Ask::FindCode) Search();
                else if (ask == Ask::Start && !AlreadyRunning()) Launch();
                Watch();
            }
            catch (const std::exception& e)
            {
                // An exception that escapes a thread takes the whole game down.
                Say(std::string("Bridge problem: ") + e.what());
            }
        }
    }

    /// Waits for one that is on its way out.
    bool BridgeHost::AlreadyRunning()
    {
        AwaitStart();
        if (!connected() && Exists()) Say("Waiting for the bridge");
        WaitFor([this] { return connected() || !Exists(); });
        if (connected()) Say(""); // nothing to report
        return connected() || Exists();
    }

    /// The one we launched counts as running, but cannot be found or stopped until it is ready.
    void BridgeHost::AwaitStart()
    {
        if (process && !Exited()) WaitFor([this] { return Exists() || connected() || Exited(); });
    }

    /// The last line of the bridge's messages that begins like this, without the beginning.
    static std::optional<std::string> LastLine(const std::filesystem::path& file, std::string_view mark)
    {
        auto text = Files::Read(file);
        std::optional<std::string> found;
        for (size_t from = 0; text && from < text->size();)
        {
            size_t end = std::min(text->find('\n', from), text->size());
            auto line = std::string_view(*text).substr(from, end - from);
            if (line.starts_with(mark) && !Text::Trim(line).empty()) found = Text::Trim(line.substr(mark.size()));
            from = end + 1;
        }
        return found;
    }

    void BridgeHost::Search()
    {
        if (!StopRunning()) { Tell(Status()); return; }
        Launch(true);
        while (process && !Exited())
        {
            if (auto line = LastLine(launch().output, "")) Say(*line); // "Trying activation code 3 of 45"
            if (Ask now = Asked(); now == Ask::Stop || now == Ask::Restart) Signal(); // carried out afterwards
            if (Quit(StepMs)) { Signal(); return; }
        }
        if (!process) { Tell(Status()); return; }
        DWORD code = ExitCode();
        Tell(code == 0 ? "Activation code found and saved. The bridge now allows incline control."
                       : "No activation code: " + LastLine(launch().output, ErrorMark).value_or("the bridge failed"));
        Forget();
        searches++;
        if (code == SearchStopped) Say("Bridge stopped");
        else if (Asked() != Ask::Stop) Launch();
    }

    void BridgeHost::Launch(bool findCode)
    {
        auto how = launch();
        std::error_code error;
        if (!std::filesystem::is_regular_file(how.program, error)) { Say("Bridge not found: install the mod again"); return; }
        Say("Starting the bridge");
        std::filesystem::create_directories(how.output.parent_path(), error);
        Forget();
        // Without a window, not just with a hidden one: we start before the game has its own, and the bridge's could keep the focus from it.
        // It does not inherit the game's open files and connections.
        auto command = std::format(L"\"{}\" {}", how.program.native(), how.Arguments(GetCurrentProcessId(), findCode));
        auto folder = how.program.parent_path();
        STARTUPINFOW info{ .cb = sizeof info, .dwFlags = STARTF_FORCEOFFFEEDBACK };
        PROCESS_INFORMATION started{};
        if (!CreateProcessW(how.program.c_str(), command.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, folder.c_str(), &info, &started))
        {
            Say(std::format("Bridge: Windows cannot start it (error {})", GetLastError()));
            return;
        }
        CloseHandle(started.hThread);
        process = started.hProcess;
        hasProcess = true;
    }

    bool BridgeHost::Exited() const { return !process || WaitForSingleObject(process, 0) == WAIT_OBJECT_0; }

    unsigned long BridgeHost::ExitCode() const
    {
        DWORD code = 1;
        GetExitCodeProcess(process, &code);
        return code;
    }

    void BridgeHost::Forget()
    {
        if (process) CloseHandle(process);
        process = nullptr;
        hasProcess = false;
    }

    /// Notices when the one we started ends, and why.
    void BridgeHost::Watch()
    {
        if (!process || !Exited()) return;
        DWORD code = ExitCode();
        Say(code == 0 ? "Bridge stopped" : std::string(ProblemMark) + LastLine(launch().output, ErrorMark).value_or(std::format("stopped with code {}", code)));
        if (code == StillRaised) Tell(Status());
        Forget();
    }

    /// Returns true once no bridge is running.
    bool BridgeHost::StopRunning()
    {
        AwaitStart();
        if (!Exists())
        {
            if (!connected()) return true;
            Say("Close the bridge's window first: it is an older version");
            return false;
        }
        Say("Stopping the bridge");
        Signal();
        if (WaitFor([this] { return !Exists(); }))
        {
            if (process && WaitForSingleObject(process, 5000) == WAIT_OBJECT_0) Watch(); // in case it has something to say
            return true;
        }
        Say("The bridge does not stop");
        return false;
    }

    bool BridgeHost::WaitFor(const std::function<bool()>& condition) const
    {
        Stopwatch clock;
        while (!condition())
            if (clock.Seconds() > GoneS || Quit(StepMs)) return false;
        return true;
    }

    /// The bridge holds this event for as long as it runs, and stops when it is set.
    static HANDLE OpenStop(int port) { return OpenEventW(EVENT_MODIFY_STATE | SYNCHRONIZE, FALSE, std::format(L"Local\\TreadmillBridge.Stop.{}", port).c_str()); }

    bool BridgeHost::Exists() const
    {
        HANDLE event = OpenStop(port);
        if (!event) return false;
        CloseHandle(event);
        return true;
    }

    void BridgeHost::Signal() const
    {
        HANDLE event = OpenStop(port);
        if (!event) return;
        SetEvent(event);
        CloseHandle(event);
    }
}

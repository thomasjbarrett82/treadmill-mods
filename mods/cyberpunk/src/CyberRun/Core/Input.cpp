#include "Core/Input.h"

#include <Windows.h>

namespace CyberRun
{
    static constexpr double LetGoAfter = 0.25;

    static void Send(std::uint32_t key, bool down)
    {
        // By its place on the keyboard, because games do not look at the letter.
        INPUT input{};
        input.type = INPUT_KEYBOARD;
        UINT code = MapVirtualKeyW(key, MAPVK_VK_TO_VSC_EX);
        input.ki.wScan = WORD(code & 0xFF);
        input.ki.dwFlags = KEYEVENTF_SCANCODE | (code & 0xE000 ? KEYEVENTF_EXTENDEDKEY : 0) | (down ? 0 : KEYEVENTF_KEYUP);
        SendInput(1, &input, sizeof input);
    }

    WindowsInput::WindowsInput() { thread = std::thread([this] { Watch(); }); }

    WindowsInput::~WindowsInput()
    {
        stop = true;
        thread.join();
        Hold(0, 0);
    }

    bool WindowsInput::Focused() const
    {
        DWORD process = 0;
        GetWindowThreadProcessId(GetForegroundWindow(), &process);
        return process == GetCurrentProcessId();
    }

    bool WindowsInput::Down(std::uint32_t key) const { return GetAsyncKeyState(int(key)) & 0x8000; }

    void WindowsInput::Set(std::uint32_t& held, std::uint32_t wanted)
    {
        if (held && held != wanted) Send(std::exchange(held, 0), false);
        // Again if the player has pressed the same key and let it go.
        if (wanted && (!held || !Down(wanted))) Send(held = wanted, true);
    }

    void WindowsInput::Hold(std::uint32_t f, std::uint32_t s)
    {
        std::lock_guard lock(gate);
        sinceCall.Restart();
        bool here = Focused();
        Set(forward, here ? f : 0);
        Set(sprint, here ? s : 0);
    }

    void WindowsInput::Watch()
    {
        while (!stop)
        {
            Sleep(20);
            std::lock_guard lock(gate);
            if (!forward && !sprint) continue;
            if (sinceCall.Seconds() < LetGoAfter && Focused()) continue;
            Set(forward, 0);
            Set(sprint, 0);
        }
    }

    void WindowsInput::Turn(int counts)
    {
        if (counts == 0 || !Focused()) return;
        INPUT input{};
        input.type = INPUT_MOUSE;
        input.mi.dx = counts;
        input.mi.dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_MOVE_NOCOALESCE;
        SendInput(1, &input, sizeof input);
    }

    std::string WindowsInput::Clipboard() const
    {
        std::wstring text;
        if (!OpenClipboard(nullptr)) return "";
        if (HANDLE data = GetClipboardData(CF_UNICODETEXT))
            if (auto from = static_cast<const wchar_t*>(GlobalLock(data)))
            {
                text.assign(from, wcsnlen(from, std::min<size_t>(GlobalSize(data) / sizeof(wchar_t), 1000)));
                GlobalUnlock(data);
            }
        CloseClipboard();
        return Text::Trim(Text::Utf8(std::wstring_view(text)));
    }

    // --- names ---------------------------------------------------------------------------

    static const std::vector<std::pair<std::uint32_t, std::string>>& Names()
    {
        static const auto names = [] {
            std::vector<std::pair<std::uint32_t, std::string>> all = {
                { Keys::Backspace, "Backspace" }, { VK_TAB, "Tab" }, { Keys::Enter, "Enter" }, { VK_PAUSE, "Pause" }, { VK_CAPITAL, "CapsLock" }, { VK_SPACE, "Space" },
                { Keys::PageUp, "PageUp" }, { VK_NEXT, "PageDown" }, { Keys::End, "End" }, { Keys::Home, "Home" }, { Keys::Left, "Left" }, { Keys::Up, "Up" }, { Keys::Right, "Right" },
                { Keys::Down, "Down" }, { Keys::Insert, "Insert" }, { Keys::Delete, "Delete" }, { VK_MULTIPLY, "NumPadMultiply" }, { VK_ADD, "NumPadPlus" }, { VK_SUBTRACT, "NumPadMinus" },
                { VK_DECIMAL, "NumPadPeriod" }, { VK_DIVIDE, "NumPadDivide" }, { VK_SCROLL, "ScrollLock" }, { Keys::LeftShift, "LeftShift" }, { VK_RSHIFT, "RightShift" },
                { VK_LCONTROL, "LeftControl" }, { VK_RCONTROL, "RightControl" }, { VK_LMENU, "LeftAlt" }, { VK_RMENU, "RightAlt" }, { VK_OEM_1, "Semicolon" }, { VK_OEM_PLUS, "Equals" },
                { VK_OEM_COMMA, "Comma" }, { VK_OEM_MINUS, "Minus" }, { VK_OEM_PERIOD, "Period" }, { VK_OEM_2, "Slash" }, { VK_OEM_3, "Backquote" }, { VK_OEM_4, "LeftBracket" },
                { VK_OEM_5, "Backslash" }, { VK_OEM_6, "RightBracket" }, { VK_OEM_7, "Apostrophe" } };
            for (char c = '0'; c <= '9'; c++) all.emplace_back(c, std::string(1, c)), all.emplace_back(Keys::Num0 + (c - '0'), std::string("NumPad") + c);
            for (char c = 'A'; c <= 'Z'; c++) all.emplace_back(c, std::string(1, c));
            for (int i = 1; i <= 24; i++) all.emplace_back(VK_F1 + i - 1, std::format("F{}", i));
            return all;
        }();
        return names;
    }

    std::string Keys::Name(std::uint32_t key)
    {
        for (auto& [known, name] : Names())
            if (known == key) return name;
        return std::format("Key{}", key);
    }

    std::uint32_t Keys::Find(std::string_view name)
    {
        for (auto& [key, known] : Names())
            if (Text::Same(known, name)) return key;
        return 0;
    }

    const std::vector<std::uint32_t>& Keys::All()
    {
        static const auto keys = [] {
            std::vector<std::uint32_t> all;
            for (auto& [key, name] : Names()) all.push_back(key);
            return all;
        }();
        return keys;
    }
}

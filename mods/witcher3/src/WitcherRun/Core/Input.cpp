#include "Core/Input.h"

#include <Windows.h>

namespace WitcherRun
{
    bool WindowsInput::Focused() const
    {
        DWORD process = 0;
        GetWindowThreadProcessId(GetForegroundWindow(), &process);
        return process == GetCurrentProcessId();
    }

    bool WindowsInput::Down(std::uint32_t key) const { return GetAsyncKeyState(int(key)) & 0x8000; }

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
                { VK_DECIMAL, "NumPadPeriod" }, { VK_DIVIDE, "NumPadDivide" }, { VK_SCROLL, "ScrollLock" }, { VK_LSHIFT, "LeftShift" }, { VK_RSHIFT, "RightShift" },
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

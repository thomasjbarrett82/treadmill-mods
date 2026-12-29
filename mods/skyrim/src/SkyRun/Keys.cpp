#include "Keys.h"

#include "Core/Basics.h"

#include <Windows.h>

namespace SkyRun::Keys
{
    static constexpr std::pair<std::uint32_t, std::string_view> names[] = {
        { 0x02, "1" }, { 0x03, "2" }, { 0x04, "3" }, { 0x05, "4" }, { 0x06, "5" }, { 0x07, "6" }, { 0x08, "7" }, { 0x09, "8" }, { 0x0A, "9" }, { 0x0B, "0" },
        { 0x0C, "Minus" }, { 0x0D, "Equals" }, { Backspace, "Backspace" }, { 0x0F, "Tab" },
        { 0x10, "Q" }, { 0x11, "W" }, { 0x12, "E" }, { 0x13, "R" }, { 0x14, "T" }, { 0x15, "Y" }, { 0x16, "U" }, { 0x17, "I" }, { 0x18, "O" }, { 0x19, "P" },
        { 0x1A, "LeftBracket" }, { 0x1B, "RightBracket" }, { Enter, "Enter" }, { Control, "LeftControl" },
        { 0x1E, "A" }, { 0x1F, "S" }, { 0x20, "D" }, { 0x21, "F" }, { 0x22, "G" }, { 0x23, "H" }, { 0x24, "J" }, { 0x25, "K" }, { 0x26, "L" },
        { 0x27, "Semicolon" }, { 0x28, "Apostrophe" }, { 0x29, "Backquote" }, { LeftShift, "LeftShift" }, { 0x2B, "Backslash" },
        { 0x2C, "Z" }, { 0x2D, "X" }, { 0x2E, "C" }, { V, "V" }, { 0x30, "B" }, { 0x31, "N" }, { 0x32, "M" }, { 0x33, "Comma" }, { 0x34, "Period" }, { 0x35, "Slash" },
        { RightShift, "RightShift" }, { 0x37, "NumPadMultiply" }, { Alt, "LeftAlt" }, { 0x39, "Space" }, { 0x3A, "CapsLock" },
        { 0x3B, "F1" }, { 0x3C, "F2" }, { 0x3D, "F3" }, { 0x3E, "F4" }, { 0x3F, "F5" }, { 0x40, "F6" }, { F7, "F7" }, { 0x42, "F8" }, { 0x43, "F9" }, { 0x44, "F10" },
        { 0x57, "F11" }, { 0x58, "F12" }, { 0x45, "NumLock" }, { 0x46, "ScrollLock" }, { 0x47, "NumPad7" }, { Num8, "NumPad8" }, { 0x49, "NumPad9" }, { 0x4A, "NumPadMinus" },
        { Num4, "NumPad4" }, { Num5, "NumPad5" }, { Num6, "NumPad6" }, { 0x4E, "NumPadPlus" }, { 0x4F, "NumPad1" }, { Num2, "NumPad2" }, { 0x51, "NumPad3" },
        { Num0, "NumPad0" }, { 0x53, "NumPadPeriod" }, { 0x56, "ExtraBackslash" }, { NumEnter, "NumPadEnter" }, { RightControl, "RightControl" }, { 0xB5, "NumPadDivide" }, { RightAlt, "RightAlt" },
        { 0xC5, "Pause" }, { Home, "Home" }, { Up, "Up" }, { 0xC9, "PageUp" }, { Left, "Left" }, { Right, "Right" }, { End, "End" }, { Down, "Down" }, { 0xD1, "PageDown" },
        { Insert, "Insert" }, { Delete, "Delete" },
    };

    std::string Name(std::uint32_t key)
    {
        auto found = std::ranges::find(names, key, &std::pair<std::uint32_t, std::string_view>::first);
        return found == std::end(names) ? std::format("Key{}", key) : std::string(found->second);
    }

    std::uint32_t Find(std::string_view name)
    {
        for (auto& [key, known] : names)
            if (Text::Same(known, name)) return key;
        if (name.size() > 3 && Text::Same(name.substr(0, 3), "Key"))
            if (auto number = Text::Number(name.substr(3)); number && *number > 1 && *number < 256) return std::uint32_t(*number);
        return 0;
    }

    std::wstring Typed(std::uint32_t key, bool shift, bool control, bool alt)
    {
        if (key == 0x39) return L" ";
        if (key >= 0x80 && key != 0xB5) return L""; // arrows and the like
        auto layout = GetKeyboardLayout(0);
        UINT code = MapVirtualKeyExW(key == 0xB5 ? 0xE035 : key, MAPVK_VSC_TO_VK_EX, layout);
        // The number pad types digits, whatever Num Lock says.
        static constexpr std::string_view pad = "789-456+1230.";
        if (key >= 0x47 && key <= 0x53) return std::wstring(1, wchar_t(pad[key - 0x47]));
        BYTE state[256]{};
        if (shift) state[VK_SHIFT] = 0x80;
        if (control) state[VK_CONTROL] = 0x80;
        if (alt) state[VK_MENU] = 0x80;
        if (GetKeyState(VK_CAPITAL) & 1) state[VK_CAPITAL] = 1;
        wchar_t text[8]{};
        int count = ToUnicodeEx(code, key, state, text, 8, 4, layout); // 4 = do not change what the keyboard remembers
        return count > 0 ? std::wstring(text, size_t(count)) : L"";
    }

    std::wstring Clipboard()
    {
        std::wstring text;
        if (!OpenClipboard(nullptr)) return text;
        if (HANDLE data = GetClipboardData(CF_UNICODETEXT))
            if (auto from = static_cast<const wchar_t*>(GlobalLock(data)))
            {
                text.assign(from, wcsnlen(from, std::min<size_t>(GlobalSize(data) / sizeof(wchar_t), 1000)));
                GlobalUnlock(data);
            }
        CloseClipboard();
        return text;
    }
}

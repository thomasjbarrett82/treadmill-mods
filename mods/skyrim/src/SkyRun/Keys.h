#pragma once

#include <cstdint>
#include <string>
#include <string_view>

namespace SkyRun
{
    /// Keys are numbered as in DirectInput, which the game uses. That is their place on the keyboard, not their letter.
    namespace Keys
    {
        inline constexpr std::uint32_t Escape = 0x01, Backspace = 0x0E, Enter = 0x1C, Control = 0x1D, LeftShift = 0x2A, RightShift = 0x36, F7 = 0x41,
            Num8 = 0x48, Num4 = 0x4B, Num5 = 0x4C, Num6 = 0x4D, Num2 = 0x50, Num0 = 0x52, NumEnter = 0x9C, RightControl = 0x9D, Alt = 0x38, RightAlt = 0xB8,
            Home = 0xC7, Up = 0xC8, Left = 0xCB, Right = 0xCD, End = 0xCF, Down = 0xD0, Insert = 0xD2, Delete = 0xD3, V = 0x2F;

        std::string Name(std::uint32_t key);
        /// 0 if there is no such key.
        std::uint32_t Find(std::string_view name);
        /// What the key types in the user's keyboard layout.
        std::wstring Typed(std::uint32_t key, bool shift, bool control, bool alt);
        std::wstring Clipboard();
    }
}

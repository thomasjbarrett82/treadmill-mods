#pragma once

#include <cstdint>
#include <vector>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// The keyboard, only to read it. The game does not have to be told about keys: see lua/game.lua.
    class Input
    {
    public:
        virtual ~Input() = default;
        /// Whether the game's window has the keyboard.
        virtual bool Focused() const = 0;
        /// Whether a key is down, by its number in Windows.
        virtual bool Down(std::uint32_t key) const = 0;
        virtual std::string Clipboard() const = 0;
    };

    class WindowsInput : public Input
    {
    public:
        bool Focused() const override;
        bool Down(std::uint32_t key) const override;
        std::string Clipboard() const override;
    };

    /// Keys are numbered as in Windows.
    namespace Keys
    {
        inline constexpr std::uint32_t Backspace = 0x08, Enter = 0x0D, Escape = 0x1B, PageUp = 0x21, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28,
            Insert = 0x2D, Delete = 0x2E, Num0 = 0x60, Num2 = 0x62, Num4 = 0x64, Num5 = 0x65, Num6 = 0x66, Num8 = 0x68, F7 = 0x76, Clear = 0x0C;
        std::string Name(std::uint32_t key);
        /// 0 if there is no such key.
        std::uint32_t Find(std::string_view name);
        /// Every key with a name.
        const std::vector<std::uint32_t>& All();
    }
}

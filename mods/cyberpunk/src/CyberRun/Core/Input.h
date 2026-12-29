#pragma once

#include <atomic>
#include <cstdint>
#include <mutex>
#include <thread>
#include <vector>

#include "Core/Basics.h"

namespace CyberRun
{
    /// The keyboard and mouse. The mod plays the game as a person does: it holds "forward" and turns with the mouse.
    class Input
    {
    public:
        virtual ~Input() = default;
        /// Whether the game's window has the keyboard.
        virtual bool Focused() const = 0;
        /// Whether a key is down, by its number in Windows.
        virtual bool Down(std::uint32_t key) const = 0;
        /// Which keys the mod holds down, until the next call. None = 0.
        virtual void Hold(std::uint32_t forward, std::uint32_t sprint) = 0;
        /// Moves the mouse sideways.
        virtual void Turn(int counts) = 0;
        virtual std::string Clipboard() const = 0;
    };

    /// The real ones. Lets go of the keys by itself when the game stops calling or loses the keyboard, so that they cannot stay
    /// down in another program.
    class WindowsInput : public Input
    {
    public:
        WindowsInput();
        ~WindowsInput() override;
        bool Focused() const override;
        bool Down(std::uint32_t key) const override;
        void Hold(std::uint32_t forward, std::uint32_t sprint) override;
        void Turn(int counts) override;
        std::string Clipboard() const override;

    private:
        void Set(std::uint32_t& held, std::uint32_t wanted);
        void Watch();
        mutable std::mutex gate; // guards what follows
        std::uint32_t forward = 0, sprint = 0;
        Stopwatch sinceCall;
        std::atomic<bool> stop = false;
        std::thread thread;
    };

    /// Keys are numbered as in Windows.
    namespace Keys
    {
        inline constexpr std::uint32_t Backspace = 0x08, Enter = 0x0D, Escape = 0x1B, PageUp = 0x21, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28,
            Insert = 0x2D, Delete = 0x2E, W = 0x57, Num0 = 0x60, Num2 = 0x62, Num4 = 0x64, Num5 = 0x65, Num6 = 0x66, Num8 = 0x68, F7 = 0x76, LeftShift = 0xA0, Clear = 0x0C;
        std::string Name(std::uint32_t key);
        /// 0 if there is no such key.
        std::uint32_t Find(std::string_view name);
        /// Every key with a name.
        const std::vector<std::uint32_t>& All();
    }
}

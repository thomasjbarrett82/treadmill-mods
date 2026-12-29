#pragma once

#include "Settings.h"

namespace WitcherRun
{
    /// Notes where the autopilot is and wants to go every second, and each decision as it is made. Each start of the game
    /// begins a new file and keeps the previous one as autopilot.old.log.
    class AutopilotLog
    {
    public:
        template <class F>
        void Sample(F state)
        {
            if (started && sinceSample.Seconds() < 1) return;
            sinceSample.Restart();
            Write(state());
        }
        void Event(const std::string& what) { Write("* " + what); }

    private:
        void Write(const std::string& text)
        {
            auto file = Folder::File(Folder::Autopilot);
            if (!started)
            {
                started = true;
                std::error_code ignored;
                std::filesystem::rename(file, Folder::File("autopilot.old.log"), ignored);
            }
            Files::Append(file, Text::Now() + " " + text + "\r\n");
        }
        Stopwatch sinceSample;
        bool started = false;
    };
}

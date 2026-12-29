#pragma once

#include <atomic>
#include <functional>
#include <mutex>
#include <queue>
#include <thread>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// How to run the bridge. Asked again each time it starts.
    struct BridgeLaunch
    {
        std::filesystem::path program, config, output, activities;
        int port = 0;
        bool simulate = false, log = false;

        std::wstring Arguments(unsigned long gameId, bool findCode) const;
    };

    /// Starts and stops the bridge, on its own thread. It asks the bridge to stop and never kills it, because only the
    /// bridge can put the treadmill's incline back. The bridge also stops by itself when the game is gone.
    class BridgeHost
    {
    public:
        /// launch: called on the host's thread. connected: whether the mod is talking to a bridge now.
        BridgeHost(int port, std::function<BridgeLaunch()> launch, std::function<bool()> connected);
        /// Leaves the bridge running.
        ~BridgeHost();
        BridgeHost(const BridgeHost&) = delete;

        /// Does nothing if a bridge is already running, whoever started it.
        void Start();
        void Stop();
        void Restart();
        /// Stops the bridge, lets it find the treadmill's activation code and save it in its config, and starts it again.
        void FindCode();
        /// Asks it to stop, without waiting. For when the mod itself is going away.
        void StopNow() { Signal(); }

        /// What is going on, for when the mod is not connected to the bridge.
        std::string Status() const;
        /// Whether the mod is connected to a bridge, or the one it started is still going.
        bool Running() const { return connected() || hasProcess; }
        /// How many searches for the code have ended: the config may have changed.
        int Searches() const { return searches; }
        /// The next thing to tell the player, once.
        std::optional<std::string> TakeNotice();

    private:
        enum class Ask { None, Start, Stop, Restart, FindCode };
        void Run();
        bool Quit(int ms) const;
        void Say(std::string text);
        void Tell(std::string text);
        Ask Asked() const;
        bool AlreadyRunning();
        void AwaitStart();
        void Search();
        void Launch(bool findCode = false);
        void Watch();
        bool StopRunning();
        bool WaitFor(const std::function<bool()>& condition) const;
        bool Exists() const;
        void Signal() const;
        bool Exited() const;
        unsigned long ExitCode() const;
        void Forget();

        const int port;
        const std::function<BridgeLaunch()> launch;
        const std::function<bool()> connected;
        void* quit;              // a Windows event
        void* process = nullptr; // the one we started, if any. Only for the thread
        std::atomic<bool> hasProcess = false;
        std::atomic<int> searches = 0;
        mutable std::mutex gate; // guards what follows
        Ask asked = Ask::None;
        std::string status;
        std::queue<std::string> notices;
        std::thread thread;
    };
}

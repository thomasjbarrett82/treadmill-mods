#pragma once

#include <atomic>
#include <condition_variable>
#include <mutex>
#include <queue>
#include <thread>

#include "Core/Telemetry.h"

namespace WitcherRun
{
    /// Reads the bridge on its own thread, reconnecting until destroyed. Never touches the game.
    class BridgeClient
    {
    public:
        static constexpr double StaleS = 2;

        explicit BridgeClient(int port);
        ~BridgeClient();
        BridgeClient(const BridgeClient&) = delete;

        /// The latest reading, or none if there is no trustworthy recent one.
        std::optional<Telemetry> Current() const;
        /// The latest line even if the treadmill is not answering, or none without a connection.
        std::optional<Telemetry> Latest() const;
        bool Connected() const { return connected; }
        /// Another number for each connection, or 0 while there is none.
        int Connection() const { return connected ? connection.load() : 0; }
        /// The next thing the bridge wants to tell the player, once.
        std::optional<std::string> TakeNotice();
        /// What the bridge last said about the treadmill, or "".
        std::string TreadmillStatus() const;
        /// Sends one message. False if it could not be sent.
        bool Send(const std::string& message);

    private:
        void Run();
        void Read(std::uintptr_t s);
        void Take(std::string_view line);

        const int port;
        mutable std::mutex gate; // guards what follows
        std::condition_variable wake;
        bool stop = false;
        std::uintptr_t socket;
        std::optional<Telemetry> latest;
        Stopwatch age;
        std::queue<std::string> notices;
        std::string lastNotice;

        std::atomic<bool> connected = false;
        std::atomic<int> connection = 0;
        std::thread thread;
    };
}

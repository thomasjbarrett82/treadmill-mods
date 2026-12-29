#pragma once

#include <functional>

#include "Core/Basics.h"

namespace WitcherRun
{
    enum class InclineMode { Off, Practice, On };

    /// Tells the bridge about the walk: the bridge measures it, records it and tilts the treadmill. After a lost connection
    /// everything is said again, and the bridge carries on with the same walk. Never waits for the bridge.
    class BridgeSession
    {
    public:
        /// send: one message, false if it could not be sent. connection: a number that changes with each new connection, 0 = none.
        BridgeSession(std::function<bool(const std::string&)> send, std::function<int()> connection) : send(std::move(send)), connection(std::move(connection)) {}

        void Begin(bool record, double lat, double lon);
        /// Call every frame.
        void Update(InclineMode mode, double strength, double min, double max);
        /// Whether it is time for Move. Finding the slope takes effort, so ask first.
        bool WantsMove() const { return !begin.empty() && told > 0 && sinceMove.Seconds() >= 0.1; }
        /// In metres. slopePct: of the ground ahead, or none if unknown or not walking.
        void Move(double x, double y, double z, std::optional<double> slopePct);
        void EndLap();
        void Discard();
        /// The bridge saves the activity and puts the treadmill back.
        void End();

    private:
        std::function<bool(const std::string&)> send;
        std::function<int()> connection;
        Stopwatch sinceMove;
        std::string begin, incline, inclineSent;
        bool discardUnsent = false;
        int told = 0; // the connection that has heard all this
    };
}

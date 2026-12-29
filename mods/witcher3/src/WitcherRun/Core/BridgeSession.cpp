#include "Core/BridgeSession.h"

#include <random>

namespace WitcherRun
{
    static const std::string DiscardMessage = R"({"cmd":"discard_activity"})";

    static std::string Number(double value) { return Text::Show(value, 5); }

    static std::string NewId()
    {
        std::random_device random;
        return std::format("{:08x}{:08x}{:08x}{:08x}", random(), random(), random(), random());
    }

    void BridgeSession::Begin(bool record, double lat, double lon)
    {
        begin = std::format(R"({{"cmd":"begin_session","id":"{}","record":{},"origin_lat":{},"origin_long":{}}})", NewId(), record, Number(lat), Number(lon));
        if (told != 0) told = -1; // say it at the next Update
    }

    void BridgeSession::Update(InclineMode mode, double strength, double min, double max)
    {
        incline = std::format(R"({{"cmd":"incline","mode":"{}","strength":{},"min_pct":{},"max_pct":{}}})",
            mode == InclineMode::On ? "on" : mode == InclineMode::Practice ? "practice" : "off", Number(strength), Number(min), Number(max));
        int now = connection();
        if (now == 0) { told = 0; return; }
        if (now != told)
        {
            if (discardUnsent && !send(DiscardMessage)) return;
            discardUnsent = false;
            if (!send(incline) || (!begin.empty() && !send(begin))) return; // tried again on the next frame
            told = now;
            inclineSent = incline;
        }
        else if (incline != inclineSent && send(incline)) inclineSent = incline;
    }

    void BridgeSession::Move(double x, double y, double z, std::optional<double> slopePct)
    {
        sinceMove.Restart();
        send(std::format(R"({{"cmd":"move","x":{},"y":{},"z":{},"slope_pct":{}}})", Number(x), Number(y), Number(z), slopePct ? Number(*slopePct) : "null"));
    }

    void BridgeSession::EndLap() { send(R"({"cmd":"end_lap"})"); }

    void BridgeSession::Discard()
    {
        // This also makes the bridge discard it if the message gets lost.
        if (auto at = begin.find(R"("record":true)"); at != std::string::npos) begin.replace(at, 13, R"("record":false)");
        discardUnsent = !send(DiscardMessage);
    }

    void BridgeSession::End()
    {
        if (begin.empty()) return;
        begin.clear();
        send(R"({"cmd":"end_session"})"); // if this gets lost, so has the connection, and the bridge ends it by itself
    }
}

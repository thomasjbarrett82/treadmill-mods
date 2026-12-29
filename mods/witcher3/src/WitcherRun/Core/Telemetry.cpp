#include "Core/Telemetry.h"

#include <nlohmann/json.hpp>

namespace WitcherRun
{
    std::optional<Telemetry> Telemetry::Parse(std::string_view line)
    {
        try
        {
            auto json = nlohmann::json::parse(line);
            auto number = [&](const char* name) -> std::optional<double> {
                auto it = json.find(name);
                return it == json.end() || it->is_null() ? std::nullopt : std::optional(it->get<double>());
            };
            auto text = [&](const char* name) -> std::string {
                auto it = json.find(name);
                return it == json.end() || it->is_null() ? "" : it->get<std::string>();
            };
            Telemetry t;
            t.speedMps = json.at("speed_mps").get<double>();
            t.stale = json.at("stale").get<bool>();
            t.inclinePct = number("incline_pct");
            t.canIncline = json.value("can_incline", false);
            t.status = text("status");
            t.sessionM = number("session_m");
            t.sessionS = number("session_s");
            t.slopePct = number("slope_pct").value_or(0);
            t.practicePct = number("practice_pct");
            t.notice = text("notice");
            return t.speedMps >= 0 && t.speedMps < 15 ? std::optional(t) : std::nullopt;
        }
        catch (const nlohmann::json::exception&) { return std::nullopt; }
    }
}

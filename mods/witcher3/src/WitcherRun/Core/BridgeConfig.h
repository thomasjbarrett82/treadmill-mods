#pragma once

#include <vector>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// Reads and changes the bridge's config file (simple TOML), keeping its comments and layout: a C++ version of
    /// bridge/src/Shared/BridgeConfig.cs. The file is read again for every change, so edits made by hand are not lost. The
    /// bridge has to restart to notice a change. The setters return false if the file could not be written.
    class BridgeConfig
    {
    public:
        static constexpr auto FileName = "config.local.toml";
        static const std::vector<std::string> StopKeys;

        explicit BridgeConfig(std::filesystem::path path) : path(std::move(path)) {}
        const std::filesystem::path& FilePath() const { return path; }
        /// The file the bridge itself would find: in its folder or the nearest one above. Beside the program if there is none yet.
        static std::filesystem::path PathFor(const std::filesystem::path& program);

        // The defaults are the bridge's own.
        std::string Address() const { return String("address", ""); }
        bool SetAddress(const std::string& v) { return Write("address", Quote(v)); }
        double Smoothing() const { return Number("ema_s", 1); }
        bool SetSmoothing(double v) { return Write("ema_s", Format(v)); }
        double SignalLostAfter() const { return Number("stale_s", 2); }
        bool SetSignalLostAfter(double v) { return Write("stale_s", Format(v)); }
        double ReadTimeout() const { return Number("read_timeout_s", 3); }
        bool SetReadTimeout(double v) { return Write("read_timeout_s", Format(v)); }
        std::string StopKey() const { return String("panic_key", "end"); }
        bool SetStopKey(const std::string& v) { return Write("panic_key", Quote(v)); }
        bool InclineEnabled() const { return Get("incline.enabled") == "true"; }
        bool SetInclineEnabled(bool v) { return Write("incline.enabled", v ? "true" : "false"); }
        bool HasActivationCode() const { return IsCode(String("incline.activation_code", "")); } // the code itself never leaves this class
        bool SetActivationCode(const std::string& v) { return Write("incline.activation_code", Quote(v)); }
        double InclineMin() const { return Number("incline.min_pct", 0); }
        double InclineMax() const { return Number("incline.max_pct", 10); }
        double InclineReset() const { return Number("incline.reset_pct", 0); }
        /// Changes any of the limits. The others give way, because the bridge refuses to start unless min <= reset <= max.
        bool SetIncline(std::optional<double> min, std::optional<double> max, std::optional<double> reset);

        static bool IsAddress(const std::string& text);
        static bool IsCode(const std::string& text);

    private:
        using Lines = std::vector<std::string>;
        static std::string Quote(const std::string& text);
        static std::string Format(double value);
        std::string String(const std::string& key, const std::string& other) const;
        double Number(const std::string& key, double other) const;
        std::optional<std::string> Get(const std::string& key) const;
        bool Write(const std::string& key, const std::string& value);
        /// None if there is a file but it cannot be read.
        std::optional<Lines> Load() const;
        bool Save(const Lines& lines);
        std::filesystem::path path;
    };
}

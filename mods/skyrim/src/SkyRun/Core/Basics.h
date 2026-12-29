#pragma once

#include <algorithm>
#include <chrono>
#include <cmath>
#include <filesystem>
#include <format>
#include <numbers>
#include <optional>
#include <string>
#include <string_view>

namespace SkyRun
{
    /// Skyrim's lengths are in its own units: a character of 128 units is 1.83 m tall.
    inline constexpr double UnitsPerMetre = 69.99125;
    inline constexpr double MphPerMps = 1 / 0.44704;

    /// A position in the game, in its units: x east, y north, z up.
    struct Vec3
    {
        float x = 0, y = 0, z = 0;
        Vec3 operator+(const Vec3& o) const { return { x + o.x, y + o.y, z + o.z }; }
        Vec3 operator-(const Vec3& o) const { return { x - o.x, y - o.y, z - o.z }; }
        Vec3 operator*(float f) const { return { x * f, y * f, z * f }; }
        double Length() const { return std::sqrt(double(x) * x + double(y) * y + double(z) * z); }
        double Flat() const { return std::hypot(double(x), double(y)); }
    };

    /// Headings are in degrees, clockwise from north, as in the game (which uses radians).
    namespace Angle
    {
        /// From b to a the short way round, from -180 to 180.
        inline double Difference(double a, double b)
        {
            double d = std::fmod(a - b, 360);
            return d >= 180 ? d - 360 : d < -180 ? d + 360 : d;
        }
        inline double Rad(double degrees) { return degrees * std::numbers::pi / 180; }
        inline double Deg(double radians) { return radians * 180 / std::numbers::pi; }
        inline double Of(double dx, double dy) { return Deg(std::atan2(dx, dy)); }
    }

    /// Time since something happened.
    class Stopwatch
    {
    public:
        void Restart() { start = Clock::now(); }
        double Seconds() const { return std::chrono::duration<double>(Clock::now() - start).count(); }

    private:
        using Clock = std::chrono::steady_clock;
        Clock::time_point start = Clock::now();
    };

    enum class Units { Imperial, Metric };

    namespace UnitText
    {
        std::string Speed(double mps, Units units);
        std::string Distance(double metres, Units units);
        std::string Pace(double mps, Units units);
        std::string Duration(double seconds);
    }

    namespace Text
    {
        std::string Trim(std::string_view text);
        std::string Lower(std::string_view text);
        /// Whether two texts are the same apart from capitals.
        bool Same(std::string_view a, std::string_view b);
        /// The whole text as a number, or none.
        std::optional<double> Number(std::string_view text);
        /// With up to this many decimals, and no more than needed.
        std::string Show(double value, int decimals = 2);
        std::wstring Wide(std::string_view utf8);
        std::string Utf8(std::wstring_view wide);
        std::string Utf8(const std::filesystem::path& path);
        /// The local time, for logs.
        std::string Now();
    }

    namespace Files
    {
        /// None if it cannot be read.
        std::optional<std::string> Read(const std::filesystem::path& path);
        /// Through a temporary file, so that a crash cannot leave half a file behind. False if it fails.
        bool Write(const std::filesystem::path& path, std::string_view text);
        /// For logs: a failure does not matter.
        void Append(const std::filesystem::path& path, std::string_view text);
    }
}

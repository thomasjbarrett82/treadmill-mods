#include "Core/Basics.h"

#include <charconv>
#include <ctime>
#include <fstream>
#include <sstream>

#include <Windows.h>

namespace WitcherRun
{
    static double Unit(Units u) { return u == Units::Imperial ? 1609.344 : 1000; }

    std::string UnitText::Speed(double mps, Units u) { return std::format("{:.1f} {}", mps * 3600 / Unit(u), u == Units::Imperial ? "mph" : "km/h"); }
    std::string UnitText::Distance(double metres, Units u) { return std::format("{:.2f} {}", metres / Unit(u), u == Units::Imperial ? "mi" : "km"); }

    std::string UnitText::Pace(double mps, Units u)
    {
        const char* per = u == Units::Imperial ? "/mi" : "/km";
        return mps < 0.1 ? std::format("-- {}", per) : Duration(Unit(u) / mps) + " " + per;
    }

    std::string UnitText::Duration(double seconds)
    {
        long long s = std::llround(seconds);
        return s >= 3600 ? std::format("{}:{:02}:{:02}", s / 3600, s / 60 % 60, s % 60) : std::format("{}:{:02}", s / 60, s % 60);
    }

    std::string Text::Trim(std::string_view text)
    {
        auto from = text.find_first_not_of(" \t\r\n");
        return from == std::string_view::npos ? "" : std::string(text.substr(from, text.find_last_not_of(" \t\r\n") - from + 1));
    }

    std::string Text::Lower(std::string_view text)
    {
        std::string result(text);
        for (char& c : result)
            if (c >= 'A' && c <= 'Z') c += 'a' - 'A';
        return result;
    }

    bool Text::Same(std::string_view a, std::string_view b) { return Lower(a) == Lower(b); }

    std::optional<double> Text::Number(std::string_view text)
    {
        double value;
        auto [end, error] = std::from_chars(text.data(), text.data() + text.size(), value);
        return error == std::errc() && end == text.data() + text.size() && std::isfinite(value) ? std::optional(value) : std::nullopt;
    }

    std::string Text::Show(double value, int decimals)
    {
        std::string text = std::format("{:.{}f}", value, decimals);
        if (text.contains('.')) text.erase(text.find_last_not_of('0') + 1);
        if (text.ends_with('.')) text.pop_back();
        return text == "-0" ? "0" : text;
    }

    std::wstring Text::Wide(std::string_view utf8)
    {
        std::wstring result(MultiByteToWideChar(CP_UTF8, 0, utf8.data(), int(utf8.size()), nullptr, 0), L'\0');
        MultiByteToWideChar(CP_UTF8, 0, utf8.data(), int(utf8.size()), result.data(), int(result.size()));
        return result;
    }

    std::string Text::Utf8(std::wstring_view wide)
    {
        std::string result(WideCharToMultiByte(CP_UTF8, 0, wide.data(), int(wide.size()), nullptr, 0, nullptr, nullptr), '\0');
        WideCharToMultiByte(CP_UTF8, 0, wide.data(), int(wide.size()), result.data(), int(result.size()), nullptr, nullptr);
        return result;
    }

    std::string Text::Utf8(const std::filesystem::path& path) { return Utf8(std::wstring_view(path.native())); }

    std::string Text::Now()
    {
        SYSTEMTIME t;
        GetLocalTime(&t);
        return std::format("{:04}-{:02}-{:02} {:02}:{:02}:{:02}.{}", t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, t.wMilliseconds / 100);
    }

    std::optional<std::string> Files::Read(const std::filesystem::path& path)
    {
        // Others may be writing to it or replacing it.
        HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (file == INVALID_HANDLE_VALUE) return std::nullopt;
        std::string text;
        char buffer[4096];
        DWORD count;
        bool good;
        while ((good = ReadFile(file, buffer, sizeof buffer, &count, nullptr)) && count > 0) text.append(buffer, count);
        CloseHandle(file);
        return good ? std::optional(text) : std::nullopt;
    }

    bool Files::Write(const std::filesystem::path& path, std::string_view text)
    {
        std::error_code ignored;
        std::filesystem::create_directories(path.parent_path(), ignored);
        auto temp = path;
        temp += L".tmp";
        {
            std::ofstream file(temp, std::ios::binary | std::ios::trunc);
            file.write(text.data(), std::streamsize(text.size()));
            file.close();
            if (file && MoveFileExW(temp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) return true;
        }
        std::filesystem::remove(temp, ignored); // it may hold the activation code
        return false;
    }

    void Files::Append(const std::filesystem::path& path, std::string_view text)
    {
        std::error_code ignored;
        std::filesystem::create_directories(path.parent_path(), ignored);
        std::ofstream(path, std::ios::binary | std::ios::app).write(text.data(), std::streamsize(text.size()));
    }
}

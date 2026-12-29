#include "Core/BridgeConfig.h"

#include <regex>

namespace WitcherRun
{
    static const std::regex Header(R"(^\s*\[\s*([^\[\]]+?)\s*\]\s*(#.*)?$)");
    static const std::regex Entry(R"re(^(\s*([\w-]+)\s*=\s*)("(?:[^"\\]|\\.)*"|'[^']*'|[^#]*?)(\s*(?:#.*)?)$)re");
    static const std::regex AddressShape("([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}"), CodeShape("([0-9A-Fa-f]{2})+");

    const std::vector<std::string> BridgeConfig::StopKeys = { "end", "pause", "f8", "f9", "f10", "f12" };

    std::filesystem::path BridgeConfig::PathFor(const std::filesystem::path& program)
    {
        std::error_code error;
        auto start = std::filesystem::absolute(program, error).parent_path();
        for (auto folder = start;; folder = folder.parent_path())
        {
            if (std::filesystem::exists(folder / FileName, error)) return folder / FileName;
            if (folder == folder.parent_path()) return start / FileName;
        }
    }

    bool BridgeConfig::IsAddress(const std::string& text) { return std::regex_match(text, AddressShape); }
    bool BridgeConfig::IsCode(const std::string& text) { return text.size() < 1000 && std::regex_match(text, CodeShape); }

    // --- the file ------------------------------------------------------------------------

    std::string BridgeConfig::Quote(const std::string& text)
    {
        std::string result = "\"";
        for (char c : text)
        {
            if (c == '\\' || c == '"') result += '\\';
            result += c;
        }
        return result + "\"";
    }

    std::string BridgeConfig::Format(double value)
    {
        std::string text = Text::Show(value, 3);
        return text.contains('.') ? text : text + ".0";
    }

    std::string BridgeConfig::String(const std::string& key, const std::string& other) const
    {
        auto v = Get(key);
        return v && v->size() >= 2 && ((*v)[0] == '"' || (*v)[0] == '\'') ? v->substr(1, v->size() - 2) : other;
    }

    double BridgeConfig::Number(const std::string& key, double other) const
    {
        auto v = Get(key);
        return v ? Text::Number(*v).value_or(other) : other;
    }

    /// The key's line, or -1. insertAt: where it would go, or -1 if its section is missing.
    static int Find(const std::vector<std::string>& lines, const std::string& key, int& insertAt)
    {
        size_t dot = key.rfind('.');
        std::string section = dot == std::string::npos ? "" : key.substr(0, dot), name = dot == std::string::npos ? key : key.substr(dot + 1), current;
        insertAt = section.empty() ? 0 : -1;
        for (int i = 0; i < int(lines.size()); i++)
        {
            std::smatch match;
            if (std::regex_match(lines[i], match, Header))
            {
                current = match[1];
                if (current == section) insertAt = i + 1;
            }
            else if (current == section && std::regex_match(lines[i], match, Entry))
            {
                if (match[2] == name) return i;
                insertAt = i + 1;
            }
        }
        return -1;
    }

    static void Put(std::vector<std::string>& lines, const std::string& key, const std::string& value)
    {
        int insertAt, at = Find(lines, key, insertAt);
        if (at >= 0)
        {
            std::smatch match;
            std::regex_match(lines[at], match, Entry);
            lines[at] = match[1].str() + value + match[4].str();
            return;
        }
        size_t dot = key.rfind('.');
        if (insertAt < 0)
        {
            lines.push_back("");
            lines.push_back("[" + key.substr(0, dot) + "]");
            insertAt = int(lines.size());
        }
        lines.insert(lines.begin() + insertAt, (dot == std::string::npos ? key : key.substr(dot + 1)) + " = " + value);
    }

    std::optional<BridgeConfig::Lines> BridgeConfig::Load() const
    {
        std::error_code error;
        if (!std::filesystem::exists(path, error)) return error ? std::nullopt : std::optional(Lines());
        auto text = Files::Read(path);
        if (!text) return std::nullopt;
        std::erase(*text, '\r');
        while (text->ends_with('\n')) text->pop_back();
        Lines lines;
        for (size_t from = 0;;)
        {
            size_t end = text->find('\n', from);
            lines.push_back(text->substr(from, end == std::string::npos ? end : end - from));
            if (end == std::string::npos) return lines;
            from = end + 1;
        }
    }

    bool BridgeConfig::Save(const Lines& lines)
    {
        std::string text;
        for (auto& line : lines) text += line + "\r\n";
        return Files::Write(path, text);
    }

    std::optional<std::string> BridgeConfig::Get(const std::string& key) const
    {
        auto lines = Load();
        int ignored, at = lines ? Find(*lines, key, ignored) : -1;
        if (at < 0) return std::nullopt;
        std::smatch match;
        std::regex_match((*lines)[at], match, Entry);
        return match[3].str();
    }

    bool BridgeConfig::Write(const std::string& key, const std::string& value)
    {
        auto lines = Load();
        if (!lines) return false;
        Put(*lines, key, value);
        return Save(*lines);
    }

    bool BridgeConfig::SetIncline(std::optional<double> min, std::optional<double> max, std::optional<double> reset)
    {
        double low = min.value_or(InclineMin()), high = max.value_or(InclineMax()), rest = reset.value_or(InclineReset());
        if (min) high = std::max(high, low);
        else if (max) low = std::min(low, high);
        if (reset) low = std::min(low, rest), high = std::max(high, rest);
        else rest = std::min(std::max(rest, low), high);
        auto lines = Load();
        if (!lines) return false;
        Put(*lines, "incline.min_pct", Format(low));
        Put(*lines, "incline.max_pct", Format(high));
        Put(*lines, "incline.reset_pct", Format(rest));
        return Save(*lines);
    }
}

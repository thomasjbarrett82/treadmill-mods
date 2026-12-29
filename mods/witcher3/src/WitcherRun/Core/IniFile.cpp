#include "Core/IniFile.h"

namespace WitcherRun
{
    IniFile::IniFile(std::string_view text)
    {
        if (text.starts_with("\xEF\xBB\xBF")) text.remove_prefix(3);
        std::string section;
        while (!text.empty())
        {
            size_t end = text.find('\n');
            std::string line = Text::Trim(text.substr(0, end));
            text.remove_prefix(end == std::string_view::npos ? text.size() : end + 1);
            if (line.empty() || line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[' && line.back() == ']') { section = Text::Trim(std::string_view(line).substr(1, line.size() - 2)); continue; }
            size_t equals = line.find('=');
            if (equals != std::string::npos && equals > 0)
                values[Text::Lower(section + "." + Text::Trim(line.substr(0, equals)))] = Text::Trim(line.substr(equals + 1));
        }
    }

    const std::string* IniFile::Find(std::string_view key) const
    {
        auto found = values.find(Text::Lower(key));
        return found == values.end() || found->second.empty() ? nullptr : &found->second;
    }

    void IniFile::Bad(std::string_view key)
    {
        auto text = Find(key);
        problems.push_back(std::format("{}={}", key, text ? *text : ""));
    }

    std::string IniFile::String(std::string_view key, std::string_view fallback) const
    {
        auto text = Find(key);
        return text ? *text : std::string(fallback);
    }

    bool IniFile::Flag(std::string_view key, bool fallback) { return Choice(key, fallback, { "False", "True" }) == 1; }

    double IniFile::Number(std::string_view key, double fallback, double min, double max)
    {
        auto text = Find(key);
        if (!text) return fallback;
        auto value = Text::Number(*text);
        if (value && *value >= min && *value <= max) return *value;
        Bad(key);
        return fallback;
    }

    int IniFile::Whole(std::string_view key, int fallback, int min, int max)
    {
        double value = Number(key, fallback, min, max);
        if (value == std::floor(value)) return int(value);
        Bad(key);
        return fallback;
    }

    int IniFile::Choice(std::string_view key, int fallback, std::initializer_list<std::string_view> names)
    {
        auto text = Find(key);
        if (!text) return fallback;
        int i = 0;
        for (auto name : names)
        {
            if (Text::Same(name, *text)) return i;
            i++;
        }
        Bad(key);
        return fallback;
    }
}

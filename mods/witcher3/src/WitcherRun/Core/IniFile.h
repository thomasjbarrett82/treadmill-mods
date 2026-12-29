#pragma once

#include <map>
#include <vector>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// A small INI reader. Bad values fall back to the default and are reported.
    class IniFile
    {
    public:
        explicit IniFile(std::string_view text);

        std::vector<std::string> problems;

        std::string String(std::string_view key, std::string_view fallback) const;
        bool Flag(std::string_view key, bool fallback);
        int Whole(std::string_view key, int fallback, int min, int max);
        double Number(std::string_view key, double fallback, double min, double max);
        /// One of several names; the result is its place in the list.
        int Choice(std::string_view key, int fallback, std::initializer_list<std::string_view> names);
        void Bad(std::string_view key);

    private:
        const std::string* Find(std::string_view key) const;
        std::map<std::string, std::string> values; // the keys are in small letters
    };
}

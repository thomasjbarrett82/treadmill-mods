#include "Core/Course.h"

#include <set>

#include <nlohmann/json.hpp>

namespace WitcherRun
{
    using nlohmann::json;

    static Vec3 Point(const json& j)
    {
        return { j.at("X").get<float>(), j.at("Y").get<float>(), j.at("Z").get<float>() };
    }

    std::optional<Course> Course::Parse(std::string_view text)
    {
        if (text.starts_with("\xEF\xBB\xBF")) text.remove_prefix(3);
        try
        {
            auto j = json::parse(text);
            Course course;
            course.name = Text::Trim(j.at("Name").get<std::string>());
            course.world = Text::Lower(j.at("World").get<std::string>()); // the others are of GTA
            if (auto d = j.find("Description"); d != j.end() && d->is_string()) course.description = d->get<std::string>();
            course.start = Point(j.at("StartPoint"));
            for (auto& p : j.at("WayPointList"))
            {
                WayPoint w{ Point(p) };
                // GTBikeV writes "False" in quotes.
                if (auto r = p.find("Routed"); r != p.end()) w.routed = !(r->is_boolean() ? !r->get<bool>() : r->is_string() && Text::Same(r->get<std::string>(), "False"));
                if (auto r = p.find("CloseByRange"); r != p.end() && r->is_number()) w.range = std::max(r->get<double>(), 5.0); // someone on foot can miss 1 m
                course.points.push_back(w);
            }
            return course.name.empty() || course.points.empty() ? std::nullopt : std::optional(course);
        }
        catch (const json::exception&) { return std::nullopt; }
    }

    std::string Course::Write(std::string_view old) const
    {
        // In steps of a centimetre: a float written in full looks like 12.300000190734863.
        auto round = [](double v) { return std::round(v * 100) / 100; };
        auto point = [&](const Vec3& p) { return nlohmann::ordered_json{ { "X", round(p.x) }, { "Y", round(p.y) }, { "Z", round(p.z) } }; };
        if (old.starts_with("\xEF\xBB\xBF")) old.remove_prefix(3);
        auto j = nlohmann::ordered_json::parse(old, nullptr, false);
        if (!j.is_object()) j = nlohmann::ordered_json::object();
        j["Name"] = name;
        j["World"] = world;
        if (description.empty()) j.erase("Description");
        else j["Description"] = description;
        j["StartPoint"] = point(start);
        auto& list = j["WayPointList"] = nlohmann::ordered_json::array();
        for (auto& p : points)
        {
            auto& w = list.emplace_back(point(p.at));
            if (!p.routed) w["Routed"] = "False"; // as GTBikeV writes it
            if (p.range != WayPoint().range) w["CloseByRange"] = round(p.range);
        }
        return j.dump(2, ' ', false, nlohmann::json::error_handler_t::replace) + "\n";
    }

    std::vector<Course> Course::Load(const std::vector<std::filesystem::path>& folders)
    {
        struct Entry { std::string description; bool forRunning; };
        std::map<std::string, Entry> entries;
        std::set<std::string> names;
        std::vector<Course> courses;
        for (auto& folder : folders)
        {
            std::error_code error;
            for (std::filesystem::directory_iterator it(folder, error), end; !error && it != end; it.increment(error))
            {
                if (!Text::Same(Text::Utf8(it->path().extension()), ".json")) continue;
                auto text = Files::Read(it->path());
                if (!text) continue;
                if (!Text::Same(Text::Utf8(it->path().filename()), "courses.json"))
                {
                    if (auto course = Parse(*text); course && names.insert(course->name).second) courses.push_back(std::move(*course));
                    continue;
                }
                auto index = json::parse(*text, nullptr, false);
                if (!index.is_object() || !index.contains("CourseList") || !index["CourseList"].is_array()) continue;
                for (auto& e : index["CourseList"])
                {
                    if (!e.is_object() || !e.contains("Name") || !e["Name"].is_string()) continue;
                    bool running = !e.contains("Type") || !e["Type"].is_array() || std::ranges::contains(e["Type"], json("run"));
                    bool described = e.contains("Description") && e["Description"].is_string();
                    entries.try_emplace(e["Name"].get<std::string>(), Entry{ described ? e["Description"].get<std::string>() : "", running });
                }
            }
        }
        for (auto& course : courses)
            if (auto entry = entries.find(course.name); entry != entries.end())
            {
                if (!entry->second.description.empty()) course.description = entry->second.description;
                course.forRunning = entry->second.forRunning;
            }
        std::ranges::sort(courses, {}, [](const Course& c) { return Text::Lower(c.name); });
        return courses;
    }

    CourseProgress::CourseProgress(Course c, int i) : course(std::move(c)), index(i >= 0 && i < int(course.points.size()) ? i : 0) {}

    bool CourseProgress::Update(const Vec3& here)
    {
        auto next = Next();
        if (!next || (next->at - here).Flat() > next->range) return false;
        index++;
        return true;
    }

    ProgressStore::ProgressStore(std::filesystem::path p) : path(std::move(p))
    {
        auto text = Files::Read(path).value_or("");
        for (size_t from = 0; from < text.size();)
        {
            size_t end = std::min(text.find('\n', from), text.size());
            std::string line = Text::Trim(text.substr(from, end - from));
            from = end + 1;
            size_t space = line.find(' ');
            if (space == std::string::npos) continue;
            if (auto index = Text::Number(line.substr(0, space)); index && *index > 0 && *index < 1e6) saved[line.substr(space + 1)] = int(*index);
        }
    }

    int ProgressStore::Get(const std::string& course) const
    {
        auto found = saved.find(course);
        return found == saved.end() ? 0 : found->second;
    }

    void ProgressStore::Set(const std::string& course, int index)
    {
        if (index <= 0) saved.erase(course);
        else saved[course] = index;
        std::string text;
        for (auto& [name, at] : saved) text += std::format("{} {}\n", at, name);
        Files::Write(path, text);
    }
}

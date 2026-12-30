#include "Library.h"

#include <Windows.h>
#include <shellapi.h>

#include <nlohmann/json.hpp>

namespace CourseBuilder
{
    static std::vector<std::filesystem::path> CourseFiles(const std::filesystem::path& folder)
    {
        std::vector<std::filesystem::path> files;
        std::error_code error;
        for (std::filesystem::directory_iterator it(folder, error), end; !error && it != end; it.increment(error))
            if (Text::Same(Text::Utf8(it->path().extension()), ".json") && !Text::Same(Text::Utf8(it->path().filename()), "courses.json")) files.push_back(it->path());
        return files;
    }

    /// To metres from the game's units, or the other way round.
    static Course Scaled(Course course, double by)
    {
        if constexpr (Scale != 1)
        {
            course.start = course.start * float(by);
            for (auto& p : course.points) p.at = p.at * float(by);
        }
        return course;
    }

    std::set<std::string> Library::Index() const
    {
        std::set<std::string> names;
        auto text = indexed ? Files::Read(folder / "courses.json") : std::nullopt;
        auto index = nlohmann::json::parse(text.value_or(""), nullptr, false);
        if (index.is_object() && index.contains("CourseList") && index["CourseList"].is_array())
            for (auto& e : index["CourseList"])
                if (e.is_object() && e.contains("Name") && e["Name"].is_string()) names.insert(e["Name"].get<std::string>());
        return names;
    }

    std::vector<Course> Library::Theirs() const
    {
        auto names = Index();
        if (names.empty()) return {};
        auto courses = Course::Load({ folder });
        std::erase_if(courses, [&](const Course& c) { return !names.contains(c.name); });
        for (auto& c : courses) c = Scaled(std::move(c), 1 / Scale);
        return courses;
    }

    std::vector<Library::Item> Library::List() const
    {
        auto items = All();
        std::erase_if(items, [names = Index()](const Item& i) { return names.contains(i.course.name); });
        return items;
    }

    std::vector<Library::Item> Library::All() const
    {
        std::vector<Item> items;
        for (auto& file : CourseFiles(folder))
            if (auto text = Files::Read(file))
                if (auto course = Course::Parse(*text)) items.push_back({ Text::Utf8(file.filename()), Scaled(std::move(*course), 1 / Scale) });
        std::ranges::sort(items, {}, [](const Item& i) { return Text::Lower(i.course.name); });
        return items;
    }

    std::optional<std::filesystem::path> Library::FileOf(const std::string& id) const
    {
        for (auto& item : List())
            if (item.id == id) return folder / Text::Wide(id);
        return std::nullopt;
    }

    std::string Library::Check(const Course& course)
    {
        if (course.name.empty()) return "Give the course a name.";
        // The mod keeps the progress by name, one line each.
        if (course.name.size() > 100 || std::ranges::any_of(course.name, [](char c) { return static_cast<unsigned char>(c) < 32; })) return "That name is too long, or has characters that cannot be used.";
        if (course.description.size() > 2000) return "The description is too long.";
        if (course.points.empty()) return "Add at least one waypoint after the start.";
        if (course.points.size() > 1000) return "A course can have at most 1000 waypoints.";
        auto good = [](const Vec3& p) { return std::abs(p.x) < 20000 && std::abs(p.y) < 20000 && std::abs(p.z) < 5000; }; // not if it is no number
        if (!good(course.start) || !std::ranges::all_of(course.points, [&](auto& p) { return good(p.at) && p.range >= 5 && p.range <= 200; })) return "A waypoint is outside of the map, or is reached from less than 5 m or more than 200 m.";
        return "";
    }

    static std::string FileName(const std::string& course)
    {
        std::string name;
        for (char c : course.substr(0, 60))
        {
            bool plain = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-';
            if (plain) name += c;
            else if (!name.empty() && name.back() != '_') name += '_';
        }
        while (name.ends_with('_')) name.pop_back();
        // Some short names, such as CON, are devices. And courses.json is the index.
        return name.size() < 5 || Text::Same(name, "courses") ? "course_" + name : name;
    }

    std::string Library::Save(std::string& id, const Course& course) const
    {
        if (auto problem = Check(course); !problem.empty()) return problem;
        std::optional<std::filesystem::path> file;
        if (!id.empty() && !(file = FileOf(id))) return "The file of this course is no longer there. Save it as a new course.";
        // The mod shows only the first of several with the same name.
        auto taken = All();
        for (auto& other : Course::Load(others)) taken.push_back({ "", other });
        for (auto& other : taken)
            if ((other.id.empty() || other.id != id) && Text::Same(other.course.name, course.name)) return "There is already a course with this name.";
        std::string old;
        if (file)
        {
            auto text = Files::Read(*file);
            if (!text) return "Could not read the course's file.";
            old = *text;
        }
        else
        {
            auto name = FileName(course.name);
            std::error_code error;
            for (int i = 1; !file || std::filesystem::exists(*file, error); i++) file = folder / (name + (i > 1 ? std::format("_{}", i) : "") + ".json");
        }
        if (!Files::Write(*file, Scaled(course, Scale).Write(old))) return "Could not write the file " + Text::Utf8(*file) + ".";
        id = Text::Utf8(file->filename());
        return "";
    }

    std::string Library::Delete(const std::string& id) const
    {
        auto file = FileOf(id);
        if (!file) return "The file of this course is no longer there.";
        return remove(*file) ? "" : "Could not delete the file.";
    }

    bool Library::Recycle(const std::filesystem::path& file)
    {
        auto from = std::filesystem::absolute(file).native() + L'\0'; // a list, which ends with two zeros
        SHFILEOPSTRUCTW what{};
        what.wFunc = FO_DELETE;
        what.pFrom = from.c_str();
        what.fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI;
        return SHFileOperationW(&what) == 0 && !what.fAnyOperationsAborted;
    }
}

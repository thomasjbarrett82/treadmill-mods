#pragma once

#include <set>

#include "Game.h"

namespace CourseBuilder
{
    /// The user's own course files, in one folder.
    class Library
    {
    public:
        /// others: folders whose courses the mod reads too. Only looked at, for their names. indexed: see Game.
        explicit Library(std::filesystem::path folder, std::vector<std::filesystem::path> others = {}, bool indexed = false) : folder(std::move(folder)), others(std::move(others)), indexed(indexed) {}

        struct Item
        {
            std::string id; // the name of the file
            Course course;
        };
        std::vector<Item> List() const;
        /// Those that came with the mod.
        std::vector<Course> Theirs() const;
        /// What is wrong with it, for the user, or empty.
        static std::string Check(const Course& course);
        /// id: the course that is changed, or empty for a new one. Afterwards the one it was saved as. Returns the problem, or empty.
        std::string Save(std::string& id, const Course& course) const;
        std::string Delete(const std::string& id) const;
        /// How to delete a file. By default to the Recycle Bin.
        std::function<bool(const std::filesystem::path&)> remove = Recycle;
        static bool Recycle(const std::filesystem::path& file);

    private:
        /// Never made from what somebody says: the file must be in the folder.
        std::optional<std::filesystem::path> FileOf(const std::string& id) const;
        std::filesystem::path folder;
        std::vector<std::filesystem::path> others;
        bool indexed;
        std::vector<Item> All() const;
        /// The names in courses.json, if those courses are the mod's.
        std::set<std::string> Index() const;
    };
}

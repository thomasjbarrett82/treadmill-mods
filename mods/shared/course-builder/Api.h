#pragma once

#include <future>
#include <map>
#include <mutex>

#include <nlohmann/json.hpp>

#include "Library.h"
#include "Planner.h"

namespace CourseBuilder
{
    struct Request
    {
        std::string method, path, host, token, body;
    };
    struct Answer
    {
        int status = 200;
        std::string type = "application/json", body;
    };

    /// Everything that the page asks for. May be called from several threads.
    class Api
    {
    public:
        struct Options
        {
            Game game;
            /// The page must send this, which other web sites do not know.
            std::string token;
            /// As the browser calls this server, such as 127.0.0.1:1234. Other names may be another web site's trick.
            std::string host;
            /// The files of the page, by name.
            std::function<std::optional<std::string>(const std::string&)> web;
        };
        Api(Options options, ModSettings settings, Library library);
        ~Api();
        Answer Handle(const Request& request);

    private:
        /// One world at a time, as they are large.
        struct Open
        {
            std::string id;
            std::atomic<bool> cancel = false;
            std::shared_future<std::shared_ptr<const World>> loaded;
            std::shared_future<std::vector<Course>> tours;
            std::map<std::string, Leg> legs;
            ~Open() { cancel = true; } // and then waits for the threads
        };
        /// Begins to load it if it is not the one that is open.
        std::shared_ptr<Open> Get(const std::string& world);
        /// The world itself, if it is ready.
        std::shared_ptr<const World> Ready(const std::string& world);
        Leg Find(Open& open, const World& world, const Vec3& from, const WayPoint& to, WalkOn walkOn);
        nlohmann::json Ask(const Request& request, const std::string& what);
        nlohmann::json Plan(const nlohmann::json& asked);
        nlohmann::json Show(const Course& course) const;
        Course ReadCourse(const nlohmann::json& asked) const;
        Answer Picture(const std::string& what);

        Options options;
        ModSettings settings;
        Library library;
        std::mutex lock;
        std::shared_ptr<Open> open;
    };
}

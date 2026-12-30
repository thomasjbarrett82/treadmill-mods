#include "Api.h"

#include <nlohmann/json.hpp>

namespace CourseBuilder
{
    using nlohmann::json;

    namespace
    {
        /// An answer that is not the usual one.
        struct Problem
        {
            int status;
            std::string text;
        };

        json Show(const Vec3& p)
        {
            auto round = [](double v) { return std::round(v * 100) / 100; };
            return { round(p.x), round(p.y), round(p.z) };
        }
        Vec3 Point(const json& j)
        {
            if (!j.is_array() || j.size() != 3) throw Problem{ 400, "A position has three numbers." };
            Vec3 p{ j[0].get<float>(), j[1].get<float>(), j[2].get<float>() };
            if (!(std::abs(p.x) < 20000 && std::abs(p.y) < 20000 && std::abs(p.z) < 5000)) throw Problem{ 400, "That is outside of the map." };
            return p;
        }

        template <class T> bool Done(const std::shared_future<T>& f) { return f.valid() && f.wait_for(std::chrono::seconds(0)) == std::future_status::ready; }
    }

    Api::Api(Options o, ModSettings s, Library l) : options(std::move(o)), settings(std::move(s)), library(std::move(l)) {}
    Api::~Api() = default;

    json Api::Show(const Course& c) const
    {
        json points = json::array();
        for (auto& p : c.points) points.push_back({ { "at", CourseBuilder::Show(p.at) }, { "routed", p.routed }, { "range", p.range } });
        return { { "name", c.name }, { "description", c.description }, { "world", WorldOf(c, options.game) }, { "start", CourseBuilder::Show(c.start) }, { "points", points } };
    }

    Course Api::ReadCourse(const json& j) const
    {
        Course c;
        c.name = Text::Trim(j.value("name", ""));
        c.description = Text::Trim(j.value("description", ""));
        auto world = j.at("world").get<std::string>();
        if (!std::ranges::contains(options.game.worlds, world, &Choice::id)) throw Problem{ 404, "There is no such world." };
        SetWorld(c, world);
        c.start = Point(j.at("start"));
        for (auto& p : j.at("points")) c.points.push_back({ Point(p.at("at")), p.value("routed", true), p.value("range", WayPoint().range) });
        if (c.points.size() > 1000) throw Problem{ 400, "A course can have at most 1000 waypoints." };
        return c;
    }

    std::shared_ptr<Api::Open> Api::Get(const std::string& world)
    {
        if (!std::ranges::contains(options.game.worlds, world, &Choice::id)) throw Problem{ 404, "There is no such world." };
        std::shared_ptr<Open> old; // ends after the lock
        std::scoped_lock hold(lock);
        if (open && open->id == world) return open;
        old = std::exchange(open, std::make_shared<Open>());
        if (old) old->cancel = true;
        open->id = world;
        open->loaded = std::async(std::launch::async, [this, world, &cancel = open->cancel]() -> std::shared_ptr<const World> {
            try { return options.game.load(world, cancel); }
            catch (const std::exception&) { return nullptr; }
        }).share();
        return open;
    }

    std::shared_ptr<const World> Api::Ready(const std::string& world)
    {
        auto now = Get(world);
        auto loaded = Done(now->loaded) ? now->loaded.get() : nullptr;
        if (!loaded) throw Problem{ 409, "The map is not ready." };
        return loaded;
    }

    Leg Api::Find(Open& now, const World& world, const Vec3& from, const WayPoint& to, WalkOn walkOn)
    {
        auto key = std::format("{} {} {} {} {} {} {} {} {}", from.x, from.y, from.z, to.at.x, to.at.y, to.at.z, to.routed, to.range, int(walkOn));
        {
            std::scoped_lock hold(lock);
            if (auto found = now.legs.find(key); found != now.legs.end()) return found->second;
        }
        auto leg = Leg::Find(world, from, to, walkOn);
        std::scoped_lock hold(lock);
        if (now.legs.size() > 3000) now.legs.clear();
        return now.legs[key] = leg;
    }

    json Api::Plan(const json& asked)
    {
        auto course = ReadCourse(asked);
        auto name = asked.at("world").get<std::string>();
        auto world = Ready(name);
        auto now = Get(name);
        auto walkOn = asked.value("direct", false) ? WalkOn::Direct : Usual;
        json legs = json::array();
        std::vector<Vec3> line{ course.start };
        for (int i = 0; i < int(course.points.size()); i++)
        {
            auto leg = Find(*now, *world, course.StartFor(i), course.points[size_t(i)], walkOn);
            json shown = json::array();
            for (auto& p : leg.line) shown.push_back(CourseBuilder::Show(p));
            legs.push_back({ { "line", shown }, { "metres", leg.metres }, { "problem", leg.problem }, { "warning", leg.warning } });
            line.insert(line.end(), leg.line.begin(), leg.line.end());
        }
        auto profile = Profile::Of(line);
        json points = json::array();
        for (auto& p : profile.points) points.push_back({ p.metres, p.at.x, p.at.y, p.at.z });
        // On the belt it is less far than in the game, when running is faster there.
        double mph = std::clamp(asked.value("mph", 3.0), 0.5, 15.0);
        double seconds = profile.metres / GameMps(mph, settings);
        return { { "legs", legs }, { "metres", profile.metres }, { "climb", profile.climb }, { "descent", profile.descent }, { "steepest", profile.steepest }, { "profile", points },
            { "seconds", seconds }, { "beltMetres", seconds * mph / MphPerMps } };
    }

    json Api::Ask(const Request& request, const std::string& what)
    {
        bool get = request.method == "GET";
        auto& game = options.game;
        if (get && what == "start")
        {
            json worlds = json::array();
            for (auto& w : game.worlds) worlds.push_back({ { "id", w.id }, { "name", w.name } });
            return { { "title", game.title }, { "worlds", worlds }, { "worldWord", game.worldWord }, { "signWord", game.signWord }, { "usual", game.usual }, { "way", game.way }, { "levels", game.levels },
                { "imperial", settings.units == Units::Imperial }, { "direct", settings.walkOn == WalkOn::Direct } };
        }
        if (get && what.starts_with("world/"))
        {
            auto now = Get(what.substr(6));
            if (!Done(now->loaded)) return { { "state", "loading" } };
            auto world = now->loaded.get();
            if (!world) return { { "state", "failed" } };
            json signs = json::array(), looks = json::array();
            for (auto& s : world->signs) signs.push_back({ { "name", s.name }, { "at", CourseBuilder::Show(s.at) } });
            for (auto& l : world->looks) looks.push_back({ { "id", l.id }, { "name", l.name } });
            return { { "state", "ready" }, { "reach", world->reach }, { "tiles", world->tiles }, { "finest", world->finest }, { "places", signs }, { "looks", looks } };
        }
        if (get && what.starts_with("tours/"))
        {
            auto now = Get(what.substr(6));
            if (!Done(now->loaded)) return { { "state", "loading" } };
            auto world = now->loaded.get();
            if (!world) return { { "state", "failed" } };
            std::unique_lock hold(lock);
            if (!now->tours.valid()) now->tours = std::async(std::launch::async, [world, &cancel = now->cancel] { return world->Courses(cancel); }).share();
            auto tours = now->tours;
            hold.unlock();
            if (!Done(tours)) return { { "state", "loading" } };
            json courses = json::array();
            for (auto& c : library.Theirs())
                if (WorldOf(c, game) == now->id) courses.push_back(Show(c));
            for (auto& t : tours.get()) courses.push_back(Show(t));
            return { { "state", "ready" }, { "courses", courses } };
        }
        if (get && what == "courses")
        {
            json courses = json::array();
            for (auto& item : library.List()) courses.push_back({ { "id", item.id }, { "course", Show(item.course) } });
            return { { "courses", courses } };
        }
        if (request.method != "POST") throw Problem{ 404, "There is no such thing." };

        auto asked = json::parse(request.body);
        if (what == "plan") return Plan(asked);
        auto from = [&] { return asked.contains("from") && !asked["from"].is_null() ? std::optional(Point(asked["from"])) : std::nullopt; };
        if (what == "snap")
        {
            auto world = Ready(asked.at("world").get<std::string>());
            double x = asked.at("x").get<double>(), y = asked.at("y").get<double>();
            if (!(std::abs(x) <= world->reach && std::abs(y) <= world->reach)) throw Problem{ 400, "That is outside of the map." };
            auto height = game.levels && asked.contains("height") && asked["height"].is_number() ? std::optional(asked["height"].get<double>()) : std::nullopt;
            auto snapped = Snap(*world, x, y, asked.value("exact", false), from(), height);
            if (!snapped) return { { "at", nullptr } };
            return { { "at", CourseBuilder::Show(snapped->at) }, { "connected", snapped->connected } };
        }
        if (what == "levels")
        {
            json levels = json::array();
            auto world = Ready(asked.at("world").get<std::string>());
            if (auto at = Point(asked.at("at")); game.levels)
                for (auto& l : Levels(*world->map, at, from())) levels.push_back(CourseBuilder::Show(l));
            return { { "levels", levels } };
        }
        if (what == "save")
        {
            auto id = asked.value("id", "");
            auto course = ReadCourse(asked.at("course"));
            std::scoped_lock hold(lock);
            if (auto problem = library.Save(id, course); !problem.empty()) throw Problem{ 422, problem };
            return { { "id", id } };
        }
        if (what == "delete")
        {
            std::scoped_lock hold(lock);
            if (auto problem = library.Delete(asked.at("id").get<std::string>()); !problem.empty()) throw Problem{ 422, problem };
            return json::object();
        }
        throw Problem{ 404, "There is no such thing." };
    }

    /// Such as picture/drawn/novigrad and tile/drawn/novigrad/12/3: from the west and from the south.
    Answer Api::Picture(const std::string& what)
    {
        std::vector<std::string> parts;
        for (size_t from = 0; from <= what.size();)
        {
            size_t end = std::min(what.find('/', from), what.size());
            parts.push_back(what.substr(from, end - from));
            from = end + 1;
        }
        std::string picture;
        if (parts.size() == 3 && parts[0] == "picture") picture = Ready(parts[2])->Picture(parts[1]);
        else if (auto x = parts.size() == 5 ? Text::Number(parts[3]) : std::nullopt, y = x ? Text::Number(parts[4]) : std::nullopt; y)
            if (auto world = Ready(parts[2]); *x >= 0 && *y >= 0 && *x < world->tiles && *y < world->tiles) picture = world->Tile(parts[1], int(*x), int(*y));
        if (picture.empty()) throw Problem{ 404, "There is no such picture." };
        return { 200, "image/png", std::move(picture) };
    }

    Answer Api::Handle(const Request& request)
    {
        auto refuse = [](int status, const std::string& text) { return Answer{ status, "application/json", json{ { "problem", text } }.dump(-1, ' ', false, json::error_handler_t::replace) }; };
        if (request.host != options.host) return refuse(403, "Wrong host.");
        if (!request.path.starts_with("/api/"))
        {
            auto name = request.path == "/" ? "index.html" : request.path.substr(std::min<size_t>(1, request.path.size()));
            auto text = request.method == "GET" ? options.web(name) : std::nullopt;
            if (!text) return refuse(404, "There is no such page.");
            for (auto& [mark, value] : { std::pair<std::string, std::string>("{{token}}", options.token), { "{{title}}", options.game.title } })
                if (auto at = text->find(mark); name == "index.html" && at != std::string::npos) text->replace(at, mark.size(), value);
            return { 200, name.ends_with(".js") ? "text/javascript; charset=utf-8" : name.ends_with(".css") ? "text/css; charset=utf-8" : "text/html; charset=utf-8", *text };
        }
        if (options.token.empty() || request.token != options.token) return refuse(403, "Open the course builder again: this page is from an earlier time.");
        auto what = request.path.substr(5);
        try
        {
            if (request.method == "GET" && (what.starts_with("picture/") || what.starts_with("tile/"))) return Picture(what);
            return { 200, "application/json", Ask(request, what).dump(-1, ' ', false, json::error_handler_t::replace) };
        }
        catch (const Problem& p) { return refuse(p.status, p.text); }
        catch (const json::exception&) { return refuse(400, "That request makes no sense."); }
    }
}

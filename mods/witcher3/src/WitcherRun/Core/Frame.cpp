#include "Core/Frame.h"

#include <nlohmann/json.hpp>

namespace WitcherRun
{
    using Json = nlohmann::json;

    static Vec3 Point(const Json& j)
    {
        Vec3 p{ j.at(0).get<float>(), j.at(1).get<float>(), j.at(2).get<float>() };
        if (!std::isfinite(p.x) || !std::isfinite(p.y) || !std::isfinite(p.z)) throw std::runtime_error("a position makes no sense");
        return p;
    }
    static Json Point(const Vec3& p) { return Json::array({ p.x, p.y, p.z }); }

    GameState GameState::Parse(std::string_view text)
    {
        auto j = Json::parse(text);
        GameState s;
        s.elapsed = std::clamp(j.at("dt").get<double>(), 0.0, 1.0);
        s.loaded = j.at("loaded").get<bool>();
        s.overlay = j.value("overlay", false);
        if (!s.loaded) return s;
        s.paused = j.at("paused").get<bool>();
        s.canMove = j.at("canMove").get<bool>();
        s.sprinting = j.at("sprinting").get<bool>();
        s.at = Point(j.at("at"));
        s.heading = j.at("heading").get<double>();
        s.rate = j.at("rate").get<double>();
        s.world = j.at("world").get<std::string>();
        s.hour = j.value("hour", 0);
        // Lua cannot tell an empty list from an empty table, so what is missing may be either.
        if (auto m = j.find("marker"); m != j.end() && m->is_array() && m->size() == 3) s.marker = Point(*m);
        if (auto g = j.find("ground"); g != j.end() && g->is_array())
            for (auto& z : *g) s.ground.push_back(z.get<double>());
        s.looked = j.value("looked", false);
        s.camera = j.value("camera", s.heading);
        s.seeId = j.value("seeId", 0);
        s.seeMissing = j.value("seeMissing", 0.0);
        s.pathId = j.value("pathId", 0);
        if (auto p = j.find("path"); p != j.end() && p->is_array())
            for (auto& point : *p) s.path.push_back(Point(point));
        if (auto n = j.find("around"); n != j.end() && n->is_object())
        {
            s.around.emplace();
            if (auto w = n->find("walkers"); w != n->end() && w->is_array())
                for (auto& one : *w)
                {
                    Walker walker{ one.at(0).get<int>(), Point(Json::array({ one.at(1), one.at(2), one.at(3) })), one.at(4).get<double>(), {} };
                    if (one.size() > 6) walker.velocity = Vec3{ one.at(5).get<float>(), one.at(6).get<float>(), 0 };
                    s.around->walkers.push_back(walker);
                }
            s.around->slowest = n->value("slowest", 0.0);
            s.around->what = n->value("what", "");
            if (auto f = n->find("free"); f != n->end() && f->is_array())
                for (auto& part : *f) s.around->free.push_back(part.get<double>());
        }
        if (auto all = j.find("places"); all != j.end())
        {
            s.places.emplace();
            for (auto& p : *all) s.places->push_back({ p.at("name").get<std::string>(), Point(p.at("at")), p.at("heading").get<double>() });
        }
        return s;
    }

    std::optional<double> GameState::Slope() const
    {
        if (ground.size() != 3) return std::nullopt;
        double first = (ground[1] - ground[0]) * 10, second = (ground[2] - ground[1]) * 10;
        if (!(std::abs(first) <= 35) || !(std::abs(second) <= 35)) return std::nullopt;
        return (first + second) / 2;
    }

    std::string Orders::Json() const
    {
        WitcherRun::Json j = { { "friendly", friendly }, { "unhurt", unhurt }, { "rested", rested }, { "wantGround", wantGround }, { "wantPlaces", wantPlaces } };
        if (go)
        {
            j["go"] = { { "kind", go->kind == Go::Kind::Walk ? "walk" : go->kind == Go::Kind::Run ? "run" : "sprint" }, { "rate", go->rate } };
            if (go->heading) j["go"]["heading"] = *go->heading;
        }
        if (view)
        {
            j["view"] = { { "heading", view->heading } };
            if (view->up) j["view"]["up"] = *view->up;
        }
        if (see) j["see"] = Point(*see), j["seeId"] = seeId;
        if (feel) j["feel"] = { { "heading", feel->heading }, { "reach", feel->reach }, { "range", feel->range } };
        if (jump) j["jump"] = { { "at", Point(jump->at) }, { "heading", jump->heading } };
        if (pathTo) j["pathTo"] = Point(*pathTo), j["pathId"] = pathId;
        if (weather) j["weather"] = *weather;
        if (hour) j["hour"] = *hour;
        if (!notices.empty()) j["notices"] = notices;
        if (!hud.empty()) j["hud"] = hud;
        if (!dots.empty())
            for (auto& d : dots) j["dots"].push_back(Point(d));
        if (goal) j["goal"] = Point(*goal), j["label"] = label;
        if (menu)
        {
            auto& m = j["menu"] = { { "title", menu->title }, { "description", menu->description }, { "selected", menu->selected }, { "above", menu->above }, { "below", menu->below } };
            m["lines"] = WitcherRun::Json::array();
            for (auto& line : menu->lines) m["lines"].push_back({ { "title", line.title }, { "value", line.value } });
        }
        // A strange name in a course file must not stop the mod.
        return j.dump(-1, ' ', false, WitcherRun::Json::error_handler_t::replace);
    }
}

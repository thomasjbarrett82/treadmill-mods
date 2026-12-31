#include "Core/Frame.h"

#include <nlohmann/json.hpp>

namespace CyberRun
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
        s.topSpeed = j.at("topSpeed").get<double>();
        s.added = j.at("added").get<double>();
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
            s.around->what = n->value("what", "");
            if (auto f = n->find("free"); f != n->end() && f->is_array())
                for (auto& part : *f) s.around->free.push_back(part.get<double>());
            if (auto h = n->find("hits"); h != n->end() && h->is_array())
                for (auto& hit : *h) s.around->hits.push_back(Point(hit));
            if (auto p = n->find("people"); p != n->end() && p->is_array())
                for (auto& one : *p) s.around->people.push_back({ one.at("id").get<std::string>(), Point(one.at("at")) });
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
        CyberRun::Json j = { { "add", add }, { "unseen", unseen }, { "unhurt", unhurt }, { "rested", rested }, { "wantGround", wantGround }, { "lookSide", lookSide }, { "lookUp", lookUp } };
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
            m["lines"] = CyberRun::Json::array();
            for (auto& line : menu->lines) m["lines"].push_back({ { "title", line.title }, { "value", line.value } });
        }
        // A strange name in a course file must not stop the mod.
        return j.dump(-1, ' ', false, CyberRun::Json::error_handler_t::replace);
    }
}

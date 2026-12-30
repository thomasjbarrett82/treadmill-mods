#pragma once

#include <thread>

#include "Api.h"
#include "TempFolder.h"
#include "Test.h"

namespace CourseBuilder
{
    using Json = nlohmann::json;

    /// Each mod's tests have this: a road of 1 km to the east from 0, 0, which climbs 50 m in its second half, and another 500 m north of
    /// it that nobody can get to from there.
    std::shared_ptr<const WalkMap> TwoRoads();

    /// A world without any ground of its own.
    struct FlatWorld : World
    {
        explicit FlatWorld(std::shared_ptr<const WalkMap> m) { map = std::move(m), reach = 2000, tiles = 4, looks = { { "plain", "Plain" } }, signs = { { "Here", { 1, 2, 3 } } }; }
        std::string Picture(const std::string& look) const override { return look == "plain" ? "whole" : ""; }
        std::string Tile(const std::string& look, int x, int y) const override { return look == "plain" ? std::format("{} {}", x, y) : ""; }
        std::optional<float> Height(const Vec3&) const override { return std::nullopt; }
        std::string Straight(std::vector<Vec3>& line) const override { return line.back().y > 400 ? "goes too far north" : ""; }
    };

    /// Asks as the page does.
    struct Page
    {
        TempFolder folder;
        Api api;
        explicit Page(Game game) : api({ game, "secret", "127.0.0.1:5", [](const std::string& name) { return name == "index.html" ? std::optional<std::string>("<{{token}}> {{title}}") : std::nullopt; } }, ModSettings(), Library(folder.path, {}, game.indexed)) {}
        Answer Ask(const std::string& what, const Json& body = nullptr) { return api.Handle({ body.is_null() ? "GET" : "POST", "/api/" + what, "127.0.0.1:5", "secret", body.is_null() ? "" : body.dump() }); }
        Json Good(const std::string& what, const Json& body = nullptr)
        {
            auto answer = Ask(what, body);
            if (answer.status != 200) FAIL(what + ": " + answer.body);
            return Json::parse(answer.body);
        }
        Json Wait(const std::string& what)
        {
            for (;;)
            {
                auto answer = Good(what);
                if (answer["state"] != "loading") return answer;
                std::this_thread::sleep_for(std::chrono::milliseconds(20));
            }
        }
    };
}

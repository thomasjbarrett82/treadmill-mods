#include <map>
#include <set>

#include "Core/LookAround.h"
#include "Test.h"

using namespace SkyRun;
static constexpr double Frame = 1 / 60.0;

static Vec3 Metres(double x, double y, double z) { return Vec3{ float(x), float(y), float(z) } * float(UnitsPerMetre); }

TEST("Glances every 20 seconds for 5 seconds and returns to the front")
{
    LookAround look(1);
    LookAround::Aim at{ 350, 0 };
    std::set<std::string> kinds;
    for (int cycle = 0; cycle < 60; cycle++)
    {
        double held = 0, front = 0;
        for (double t = 0; t < 20; t += Frame)
        {
            auto next = *look.Update(Frame, 350, at, false);
            BETWEEN(std::max(std::abs(next.heading - at.heading), std::abs(next.pitch - at.pitch)) / Frame, 0, 25); // degrees a second
            at = next;
            double side = at.heading - 350;
            BETWEEN(side, -45.01, 45.01);
            BETWEEN(at.pitch, -0.01, 20.01);
            if (std::abs(side) > 42 || at.pitch > 18.7) held += Frame, kinds.insert(side > 1 ? "right" : side < -1 ? "left" : "up");
            if (std::abs(side) < 1 && at.pitch < 1) front += Frame;
        }
        if (cycle == 0) { EQUAL(0.0, held); continue; } // starts by looking ahead
        BETWEEN(held, 4.5, 6.5);
        BETWEEN(front, 4, 9);
    }
    EQUAL(size_t(3), kinds.size());
}

TEST("Leaves the camera alone after the user moves it")
{
    for (bool glances : { true, false })
    {
        LookAround look(1);
        look.glances = glances;
        look.Update(Frame, 0, { 0, 0 }, false);
        CHECK(!look.Update(Frame, 0, { 100, 5 }, true));
        double t = 0;
        std::optional<LookAround::Aim> back;
        while (!(back = look.Update(Frame, 0, { 100, 5 }, false))) t += Frame;
        BETWEEN(t, (glances ? 20 : 5) - 0.1, (glances ? 20 : 5) + 0.1);
        BETWEEN(back->heading, 99, 100); // no jump
    }
}

TEST("Without glances it stays in front")
{
    LookAround look(1);
    look.glances = false;
    for (double t = 0; t < 100; t += Frame) BETWEEN(look.Update(Frame, 10, { 10, 0 }, false)->heading, 9.99, 10.01);
}

TEST("The camera turns smoothly when the walker jerks round")
{
    LookAround look(1);
    double walker = 0, camera = 0, speed = 0;
    for (int i = 0; i < 900; i++)
    {
        if (i > 100 && i < 160) walker += i % 7 == 0 ? 9 : -0.5; // uneven, and past north
        double next = look.Update(Frame, std::fmod(walker, 360), { camera, 0 }, false)->heading, nextSpeed = (next - camera) / Frame;
        BETWEEN(std::abs(nextSpeed - speed), 0, 2); // degrees a second, per frame
        camera = next, speed = nextSpeed;
    }
    BETWEEN(camera, walker - 0.5, walker + 0.5);
}

TEST("Looks at the sights in view more often, but not always")
{
    LookAround look(1);
    look.sideAngle = 30;
    Sight sights[] = { { "near left", Metres(-60, 80, 30), 1000, 20, 3 }, { "near right", Metres(80, 60, 30), 1000, 20, 2 }, { "behind", Metres(0, -100, 30), 1000, 20, 3 },
        { "too far", Metres(-2000, 2000, 30), 1000, 20, 3 }, { "hidden", Metres(-80, 80, 30), 1000, 20, 3 } };
    look.sights = sights;
    look.inView = [](const Sight& s) { return s.name != "hidden"; };
    std::map<std::string_view, int> counts;
    const Sight* before = nullptr;
    for (double t = 0; t < 200 * 20; t += Frame)
    {
        look.Update(Frame, 0, { 0, 0 }, false);
        if (look.Target() && look.Target() != before) counts[look.Target()->name]++;
        before = look.Target();
    }
    CHECK(!counts.contains("behind") && !counts.contains("too far") && !counts.contains("hidden"));
    CHECK(counts["near left"] > 20 && counts["near right"] > 20);
    BETWEEN(counts["near left"] + counts["near right"], 60, 180);
}

TEST("Keeps the camera on a sight while walking by")
{
    LookAround look(1);
    Sight tower[] = { { "tower", Metres(-50, 60, 20), 1000, 20, 1000 } }; // so appealing that it is always chosen
    look.sights = tower;
    double y = 0, closest = 180;
    for (double t = 0; t < 29; t += Frame, y += 1.5 * Frame)
    {
        look.eye = Metres(0, y, 0);
        double heading = look.Update(Frame, 0, { 0, 0 }, false)->heading;
        if (look.Target()) closest = std::min(closest, std::abs(Angle::Of(-50, 60 - y) - heading));
    }
    BETWEEN(closest, 0, 3);
}

TEST("Looks ahead while turning a corner")
{
    LookAround look(1);
    double walker = 0, heading = 0;
    for (double t = 0; t < 23.5; t += Frame) look.Update(Frame, walker, { 0, 0 }, false);
    // A quarter turn within a second, in the middle of a glance.
    for (double t = 0; t < 8; t += Frame)
    {
        walker = std::min(90.0, walker + 90 * Frame);
        heading = look.Update(Frame, walker, { 0, 0 }, false)->heading;
    }
    BETWEEN(heading, 89.5, 90.5);
}

TEST("Sights are plausible and named once")
{
    std::set<std::string_view> names;
    for (auto& s : Sight::All()) CHECK(names.insert(s.name).second && s.range > s.radius && std::abs(s.at.x) < 250000 && std::abs(s.at.y) < 250000 && std::abs(s.at.z) < 40000);
}

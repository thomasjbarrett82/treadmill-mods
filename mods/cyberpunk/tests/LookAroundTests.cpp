#include <map>
#include <set>

#include "Core/LookAround.h"
#include "Test.h"

using namespace CyberRun;
static constexpr double Frame = 1 / 60.0;

static Vec3 Metres(double x, double y, double z) { return Vec3{ float(x), float(y), float(z) }; }

TEST("Glances every 20 seconds for 5 seconds and returns to the front")
{
    LookAround look(1);
    LookAround::Aim at;
    std::set<std::string> kinds;
    for (int cycle = 0; cycle < 60; cycle++)
    {
        double held = 0, front = 0;
        for (double t = 0; t < 20; t += Frame)
        {
            auto next = look.Update(Frame, 350, true, false);
            BETWEEN(std::max(std::abs(next.side - at.side), std::abs(next.up - at.up)) / Frame, 0, 25); // degrees a second
            at = next;
            BETWEEN(at.side, -45.01, 45.01);
            BETWEEN(at.up, -0.01, 20.01);
            if (std::abs(at.side) > 42 || at.up > 18.7) held += Frame, kinds.insert(at.side > 1 ? "right" : at.side < -1 ? "left" : "up");
            if (std::abs(at.side) < 1 && at.up < 1) front += Frame;
        }
        if (cycle == 0) { EQUAL(0.0, held); continue; } // starts by looking ahead
        BETWEEN(held, 4.5, 6.5);
        BETWEEN(front, 4, 9);
    }
    EQUAL(size_t(3), kinds.size());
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
        look.Update(Frame, 0, true, false);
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
        double heading = look.Update(Frame, 0, true, false).side;
        if (look.Target()) closest = std::min(closest, std::abs(Angle::Of(-50, 60 - y) - heading));
    }
    BETWEEN(closest, 0, 3);
}

TEST("Looks ahead while turning a corner")
{
    LookAround look(1);
    look.upAngle = 0;
    double walker = 0;
    LookAround::Aim at;
    for (int i = 0; i < 60 * 200 && std::abs(at.side) < 40; i++) at = look.Update(Frame, walker, true, false);
    CHECK(std::abs(at.side) >= 40);
    // A quarter turn within a second, in the middle of a glance.
    for (double t = 0; t < 8; t += Frame)
    {
        walker = std::min(90.0, walker + 90 * Frame);
        at = look.Update(Frame, walker, true, false);
    }
    BETWEEN(at.side, -0.5, 0.5);
}

TEST("Comes back quickly when the user moves the mouse, and waits before the next glance")
{
    LookAround look(1);
    look.upAngle = 0;
    LookAround::Aim at;
    for (int i = 0; i < 60 * 200 && std::abs(at.side) < 40; i++) at = look.Update(Frame, 0, true, false);
    look.Update(Frame, 0, true, true); // a single frame is enough
    for (double t = 0; t < 1.8; t += Frame) at = look.Update(Frame, 0, true, false);
    EQUAL(0.0, at.side);
    for (double t = 0; t < 19.5; t += Frame) EQUAL(0.0, look.Update(Frame, 0, true, false).side);
}

TEST("Still glances when the walk is interrupted all the time")
{
    LookAround look(1);
    int glances = 0;
    bool was = false;
    for (double t = 0; t < 300; t += Frame)
    {
        auto at = look.Update(Frame, 0, std::fmod(t, 15) > 2, false); // stops for 2 s of every 15 s
        bool now = std::abs(at.side) > 15 || at.up > 8;
        if (now && !was) glances++;
        was = now;
    }
    BETWEEN(glances, 8, 15);
}

TEST("Sights are plausible and named once")
{
    std::set<std::string_view> names;
    for (auto& s : Sight::All()) CHECK(names.insert(s.name).second && s.range > s.radius && std::abs(s.at.x) < 5000 && std::abs(s.at.y) < 5000 && s.at.z > 0 && s.at.z < 600);
}

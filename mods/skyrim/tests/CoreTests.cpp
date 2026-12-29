#include <fstream>

#include "Core/Course.h"
#include "Core/IniFile.h"
#include "Core/Places.h"
#include "Core/SpeedTest.h"
#include "Core/Telemetry.h"
#include "TempFolder.h"
#include "Test.h"

using namespace SkyRun;

TEST("Walks up to 4.0 mph, jogs from 4.1 and sprints from 8")
{
    PaceSelector pace;
    pace.Update(0);
    CHECK(pace.Current() == Gait::Stopped && pace.GameMps() == 0);
    for (auto [mph, gait] : { std::pair(0.5, Gait::Walk), { 4.0, Gait::Walk }, { 4.1, Gait::Jog }, { 7.9, Gait::Jog }, { 8.0, Gait::Sprint }, { 12.0, Gait::Sprint } })
    {
        pace.Update(mph);
        CHECK(pace.Current() == gait);
    }
}

TEST("Walking matches the belt, and jogging and sprinting are livelier")
{
    PaceSelector pace;
    for (double mph : { 1.0, 2.5, 4.0 })
    {
        pace.Update(mph);
        BETWEEN(pace.GameMps() * MphPerMps, mph - 0.001, mph + 0.001);
    }
    pace.Update(4.1);
    BETWEEN(pace.GameMps() * MphPerMps, 7.39, 7.41);
    pace.Update(12);
    BETWEEN(pace.GameMps() * MphPerMps, 15.79, 15.81);
}

TEST("Does not flicker between gaits")
{
    PaceSelector pace;
    pace.Update(4.06);
    pace.Update(4.04);
    CHECK(pace.Current() == Gait::Jog);
    pace.Update(4.0);
    CHECK(pace.Current() == Gait::Walk);
    pace.Update(4.04);
    CHECK(pace.Current() == Gait::Walk);
}

TEST("The speed test measures all three gaits")
{
    auto run = [](bool obeys) {
        SpeedTest test;
        double x = 0;
        for (int i = 0; i < 10000 && !test.Done(); i++)
        {
            double own = test.CurrentGait() == Gait::Walk ? 80.1 : test.CurrentGait() == Gait::Jog ? 370 : 500;
            x += own * (obeys ? test.Rate() : 1) / 60;
            test.Update(1 / 60.0, x, 0);
        }
        return test;
    };
    auto good = run(true);
    CHECK(good.Done() && good.Proportional());
    EQUAL("", good.Problem());
    BETWEEN(good.Walk(), PaceSelector::DefaultWalk - 0.03, PaceSelector::DefaultWalk + 0.03);
    BETWEEN(good.Jog(), PaceSelector::DefaultJog - 0.1, PaceSelector::DefaultJog + 0.1);
    BETWEEN(good.Sprint(), PaceSelector::DefaultSprint - 0.1, PaceSelector::DefaultSprint + 0.1);
    CHECK(!run(false).Proportional());
}

TEST("Shows units")
{
    EQUAL("6.0 mph", UnitText::Speed(2.68224, Units::Imperial));
    EQUAL("10:00 /mi", UnitText::Pace(2.68224, Units::Imperial));
    EQUAL("-- /km", UnitText::Pace(0, Units::Metric));
    EQUAL("1.50 km", UnitText::Distance(1500, Units::Metric));
    EQUAL("1:02:05", UnitText::Duration(3725));
    EQUAL("0:59", UnitText::Duration(59.4));
}

TEST("Shows numbers the way JSON wants them")
{
    EQUAL("0", Text::Show(-0.000001, 5));
    EQUAL("-19.10637", Text::Show(-19.10637, 5));
    EQUAL("100", Text::Show(100, 5));
    EQUAL("2.5", Text::Show(2.5, 5));
}

TEST("Angles go the short way round")
{
    EQUAL(20.0, Angle::Difference(10, 350));
    EQUAL(-20.0, Angle::Difference(350, 10));
    EQUAL(-180.0, Angle::Difference(180, 0));
    EQUAL(90.0, Angle::Of(1, 0)); // east
}

TEST("The INI reader keeps going after bad values")
{
    IniFile ini("\xEF\xBB\xBF; note\r\n[Main]\r\nUnits = metric\r\nShow=maybe\r\nPort=99999\r\nEvery=12.5\r\nEmpty=\r\n[Other]\nFile=C:\\a = b\\c.exe");
    EQUAL(1, ini.Choice("MAIN.Units", 0, { "Imperial", "Metric" }));
    EQUAL(true, ini.Flag("MAIN.Show", true));
    EQUAL(47800, ini.Whole("MAIN.Port", 47800, 1, 65535));
    EQUAL(12.5, ini.Number("MAIN.Every", 20, 10, 600));
    EQUAL(3, ini.Whole("MAIN.Empty", 3, 0, 9));
    EQUAL("C:\\a = b\\c.exe", ini.String("OTHER.File", ""));
    EQUAL(size_t(2), ini.problems.size());
}

TEST("Reads the protocol's samples")
{
    std::ifstream file(SAMPLES "/telemetry.jsonl");
    std::vector<Telemetry> all;
    for (std::string line; std::getline(file, line);)
    {
        auto data = Telemetry::Parse(line);
        CHECK(data);
        all.push_back(*data);
    }
    EQUAL(size_t(3), all.size());
    CHECK(all[0].speedMps == 1.61 && !all[0].stale && !all[0].sessionM && all[0].inclinePct == 2);
    CHECK(all[1].canIncline && all[1].sessionM == 812.5 && all[1].sessionS == 340.2 && all[1].slopePct == 2.75 && all[1].practicePct == 2.5);
    CHECK(all[2].stale && !all[2].inclinePct && all[2].status == "reconnecting" && all[2].notice.starts_with("Activity saved"));
}

TEST("Refuses readings that make no sense")
{
    for (auto bad : { "", "garbage", "[]", "3", "null", "{}", R"({"speed_mps":1})", R"({"speed_mps":-1,"stale":false})", R"({"speed_mps":99,"stale":false})", R"({"speed_mps":"1","stale":false})", R"({"speed_mps":1,"stale":false,"status":5})" })
        CHECK(!Telemetry::Parse(bad));
}

TEST("Reads course files, including GTBikeV's oddities")
{
    auto course = Course::Parse(R"({"Name":"A","StartPoint":{"X":1,"Y":2,"Z":3},"WayPointList":[{"X":4,"Y":5,"Z":6,"Routed":"False","CloseByRange":1},{"X":7,"Y":8,"Z":9}]})");
    CHECK(course && course->points.size() == 2);
    CHECK(!course->points[0].routed && course->points[0].range == 5);
    CHECK(course->points[1].routed && course->points[1].range == 20);
    CHECK(course->StartFor(0).x == 1 && course->StartFor(1).x == 4);
    for (auto bad : { "", "{}", "[]", R"({"Name":"A","StartPoint":{"X":1,"Y":2,"Z":3},"WayPointList":[]})", R"({"Name":"A","StartPoint":null,"WayPointList":[{"X":4,"Y":5,"Z":6}]})", R"({"Name":"A","StartPoint":{"X":1,"Y":2,"Z":3},"WayPointList":[null]})" })
        CHECK(!Course::Parse(bad));
}

TEST("All courses that come with the mod can be read and are described")
{
    auto courses = Course::Load({ COURSES, "Z:/missing" });
    EQUAL(size_t(13), courses.size());
    for (auto& c : courses) CHECK(!c.description.empty() && c.forRunning);
}

TEST("Follows a course's progress and remembers it")
{
    auto course = *Course::Parse(R"({"Name":"Some walk","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":7000,"Y":0,"Z":0},{"X":14000,"Y":0,"Z":0}]})");
    CourseProgress progress(course, 0);
    CHECK(!progress.Update({ 5500, 0, 0 }));  // 21 m away
    CHECK(progress.Update({ 5700, 0, 900 })); // 19 m
    EQUAL(1, progress.Index());
    CHECK(progress.Update({ 14000, 0, 0 }) && progress.Finished() && !progress.Next());
    CHECK(!progress.Update({ 14000, 0, 0 }));
    EQUAL(0, CourseProgress(course, 7).Index());

    TempFolder folder;
    ProgressStore(folder / "progress.txt").Set("Some walk", 1);
    ProgressStore store(folder / "progress.txt");
    EQUAL(1, store.Get("Some walk"));
    EQUAL(0, store.Get("Another"));
    store.Set("Some walk", 0);
    EQUAL(0, ProgressStore(folder / "progress.txt").Get("Some walk"));
}

TEST("Wanders to places in the same world")
{
    std::mt19937 random(1);
    for (auto& from : Place::All())
    {
        auto to = Place::Random(from.world, from.at, random);
        CHECK(from.world == Tamriel ? to && to->world == Tamriel && to != &from : !to);
    }
}

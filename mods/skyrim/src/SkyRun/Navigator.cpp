#include "Navigator.h"

#include "Game.h"

namespace SkyRun
{
    static constexpr double Arrived = 15; // metres

    static double FlatMetres(const Vec3& a, const Vec3& b) { return (a - b).Flat() / UnitsPerMetre; }
    static std::string Show(const Vec3& p) { return std::format("({:.0f}, {:.0f}, {:.0f})", p.x, p.y, p.z); }

    Navigator::Navigator(Mover& mover, const ModSettings& settings, Overlay& overlay)
        : settings(settings), mover(mover), overlay(overlay), camera(settings, overlay), store(Folder::File(Folder::Progress))
    {
        guide.log = [this](const std::string& what) { log.Event(what); };
    }

    void Navigator::SetAutopilot(bool on)
    {
        if (on != autopilot) guide.Reset(), ResetStuck();
        autopilot = on;
    }

    // --- choosing where to go ------------------------------------------------------------

    void Navigator::StartCourse(const Course& chosen, int index)
    {
        Reset();
        CourseProgress progress(chosen, index);
        Vec3 start = chosen.StartFor(progress.Index()), way = progress.Next()->at - start;
        mover.Teleport(Tamriel, start, Angle::Of(way.x, way.y));
        overlay.Notice(std::format("{}: waypoint {} of {}.", chosen.name, progress.Index() + 1, chosen.points.size()));
        course = std::move(progress);
    }

    void Navigator::JumpTo(const Place& place)
    {
        Reset();
        mover.Teleport(place.world, place.at, 0);
        overlay.Notice(std::string(place.name));
    }

    void Navigator::Reset()
    {
        StopCourse();
        StopWandering();
        guide.Reset();
        camera.Stop();
        arrivedAt.reset();
        stuck = 0;
        sinceProgress.Restart();
    }

    void Navigator::Wander()
    {
        StopCourse();
        wander = nullptr;
        wandering = true;
        SetAutopilot(true);
    }

    // --- every tick ----------------------------------------------------------------------

    void Navigator::Update(bool counts)
    {
        status.clear();
        guided = false;
        camera.Tick();
        auto here = Game::Position();

        if (counts && course && Game::InTamriel() && course->Update(here))
        {
            ResetStuck();
            auto name = course->Of().name;
            if (course->Finished())
            {
                store.Set(name, 0);
                StopCourse();
                SetAutopilot(false);
                if (courseFinished) courseFinished(name);
            }
            else store.Set(name, course->Index());
        }

        if (counts && wandering && (!wander || FlatMetres(wander->at, here) < Arrived))
        {
            auto world = Game::World();
            wander = world ? Place::Random(world->GetFormID(), here, random) : nullptr;
            if (!wander)
            {
                StopWandering();
                overlay.Notice("Wandering works outdoors, not inside or in a walled city.");
            }
            else overlay.Notice("Next stop: " + std::string(wander->name));
        }

        if (course) status = std::format("{}   {}/{}", course->Of().name, course->Index() + 1, course->Of().points.size());
        else if (wander) status = "To " + std::string(wander->name);
    }

    void Navigator::Show()
    {
        std::vector<Vec3> dots;
        if (guided && settings.showPath)
        {
            // A dot every 3 m.
            auto path = guide.Path(60);
            double left = 0;
            for (size_t i = 1; i < path.size(); i++)
            {
                Vec3 step = path[i] - path[i - 1];
                double length = step.Length() / UnitsPerMetre;
                for (; left < length; left += 3) dots.push_back(path[i - 1] + step * float(left / length) + Vec3{ 0, 0, 12 });
                left -= length;
            }
        }
        std::optional<Vec3> goal;
        std::string label;
        if (Game::InTamriel() && (course || wander))
        {
            goal = course ? course->Next()->at : wander->at;
            label = UnitText::Distance(FlatMetres(*goal, Game::Position()), settings.units);
        }
        overlay.Way(std::move(dots), goal, label);
    }

    void Navigator::Steer(const PaceSelector& pace, double elapsed)
    {
        mover.Walk(pace);
        Target target;
        if (autopilot) target = Find();
        if (!autopilot) // not else: arriving switches it off
        {
            ResetStuck();
            return; // the game turns the character to where the camera looks
        }

        auto here = Game::Position();
        std::optional<Vec3> aim;
        if (target.straight) aim = target.at;
        else if (Game::World())
        {
            guide.EnterWorld(Game::WorldName(), Game::Plugins);
            aim = guide.Next(here, Game::Heading(), target.at, target.heightKnown, settings.walkOn, pace.GameMps());
            guided = aim.has_value();
            if (auto left = guide.Remaining(); guided && target.at && left) status += "   " + UnitText::Distance(*left, settings.units) + " to go";
            if (!guided)
            {
                aim = target.at; // straight there until there is a better way
                status += std::format("   ({})", guide.Problem());
            }
        }
        if (!aim)
        {
            status = std::format("Autopilot: {}. Steer with the camera", Game::World() ? guide.Problem() : "works only outdoors");
            ResetStuck();
            return;
        }
        status = "Autopilot   " + status;
        Vec3 way = *aim - here;
        if (way.Flat() > 20) mover.Face(Angle::Of(way.x, way.y), elapsed);
        camera.Update(elapsed);
        log.Sample([&] {
            return std::format("at {} facing {:.0f}, aim {} {:.1f} m, {} at {:.2f}, stuck {}, {}", SkyRun::Show(here), Game::Heading(), SkyRun::Show(*aim), way.Flat() / UnitsPerMetre,
                Name(pace.Current()), pace.Rate(), stuck, status);
        });
        Unstick(here, *aim, pace);
    }

    Navigator::Target Navigator::Find()
    {
        if (course && Game::InTamriel()) return { course->Next()->at, true, !course->Next()->routed };
        if (wander) return { wander->at };
        auto marker = Game::Me()->GetInfoRuntimeData().playerMapMarker.get();
        auto world = Game::World();
        if (marker && world && marker->GetWorldspace() == world)
        {
            auto at = Game::V(marker->GetPosition());
            double metres = FlatMetres(at, Game::Position());
            if (arrivedAt && ((*arrivedAt - at).Flat() > 100 || metres > 200)) arrivedAt.reset(); // another marker, or come again
            if (!arrivedAt && metres < Arrived)
            {
                arrivedAt = at;
                SetAutopilot(false);
                overlay.Notice("You have arrived.");
                return {};
            }
            if (!arrivedAt)
            {
                status = "To your map marker";
                return { at, false }; // the map does not know how high it is
            }
        }
        status = "Following the road";
        return {};
    }

    // --- getting unstuck -----------------------------------------------------------------

    void Navigator::ResetStuck()
    {
        stuck = 0;
        sinceProgress.Restart();
        progressFrom = Game::Position();
    }

    /// Autopilot only: after about 12 s without getting anywhere, hop a few metres ahead.
    void Navigator::Unstick(const Vec3& here, const Vec3& aim, const PaceSelector& pace)
    {
        if (sinceProgress.Seconds() < 4) return;
        // The slowest belt speed covers less than a metre in 4 s, so judge by the pace.
        bool moved = FlatMetres(here, progressFrom) > 4 * pace.GameMps() * 0.25;
        sinceProgress.Restart();
        progressFrom = here;
        stuck = moved ? 0 : stuck + 1;
        if (stuck > 0) log.Event(std::format("not getting anywhere ({} of 3)", stuck));
        if (stuck < 3) return;
        stuck = 0;
        Vec3 hop;
        if (guided) hop = guide.Path(6).back();
        else
        {
            Vec3 way = aim - here;
            if (way.Flat() < 35) return;
            hop = here + Vec3{ way.x, way.y, 0 } * float(std::min(1.0, 6 * UnitsPerMetre / way.Flat()));
        }
        auto ground = Game::Ground(hop);
        if (!ground && !guided) return; // over a drop
        if (ground) hop.z = *ground;
        Game::Me()->SetPosition(Game::Ni(hop + Vec3{ 0, 0, 8 }), true);
        guide.Replan();
        log.Event("hopped to " + SkyRun::Show(hop));
        progressFrom = hop;
    }
}

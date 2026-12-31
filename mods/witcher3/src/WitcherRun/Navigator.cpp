#include "Navigator.h"

namespace WitcherRun
{
    static constexpr double Arrived = 8; // metres
    static constexpr double Check = 2;   // seconds between looks at whether we get anywhere
    static constexpr int Hop = 8;        // that many times not: about 16 s

    static std::string Show(const Vec3& p) { return std::format("({:.1f}, {:.1f}, {:.1f})", p.x, p.y, p.z); }

    Navigator::Navigator(Mover& mover, const ModSettings& settings, std::filesystem::path game, std::function<void(std::string)> notice)
        : settings(settings), mover(mover), game(std::move(game)), notice(std::move(notice)), camera(settings, [this](const std::string& what) { log.Event(what); }), store(Folder::File(Folder::Progress))
    {
        guide.log = [this](const std::string& what) { log.Event(what); };
    }

    void Navigator::Enter(const std::string& land)
    {
        if (land == world) return;
        world = land;
        Reset();
        guide.Forget();
        ForgetTours();
        places.clear();
        placesKnown = false;
        camera.See({});
    }

    void Navigator::ForgetTours()
    {
        if (stopMaking) *stopMaking = true;
        if (making.valid()) oldMaking.push_back(std::move(making));
        std::erase_if(oldMaking, [](auto& f) { return f.wait_for(std::chrono::seconds(0)) == std::future_status::ready; });
        tours.reset();
    }

    void Navigator::Learn(const GameState& state, Orders& orders)
    {
        if (!placesKnown && state.places)
        {
            placesKnown = true;
            places = *state.places;
            std::ranges::sort(places, {}, [](const Place& p) { return Text::Lower(p.name); });
            camera.See(Sight::Of(places));
            log.Event(std::format("{} has {} places", world, places.size()));
        }
        orders.wantPlaces = !placesKnown;
    }

    void Navigator::PrepareMap()
    {
        guide.Prepare([game = game, world = world](const std::atomic<bool>& cancel) { return WalkMap::Load(game, world, cancel); });
    }

    const std::optional<std::vector<Course>>& Navigator::Tours()
    {
        if (tours) return tours;
        PrepareMap();
        if (making.valid())
        {
            if (making.wait_for(std::chrono::seconds(0)) != std::future_status::ready) return tours;
            tours = making.get();
        }
        else if (auto map = guide.Map(); map && placesKnown)
        {
            auto stop = stopMaking = std::make_shared<std::atomic<bool>>(false);
            making = std::async(std::launch::async, [map, stop, world = world, places = places] { return WitcherRun::Tours(world, places, *map, *stop); });
        }
        else if (guide.Unreadable()) tours.emplace();
        return tours;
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
        mover.Teleport(start, Angle::Of(way.x, way.y));
        notice(std::format("{}: waypoint {} of {}.", chosen.name, progress.Index() + 1, chosen.points.size()));
        course = std::move(progress);
    }

    void Navigator::JumpTo(const Place& place)
    {
        Reset();
        mover.Teleport(place.at, place.heading);
        notice(place.name);
    }

    void Navigator::Reset()
    {
        StopCourse();
        StopWandering();
        guide.Reset();
        arrivedAt.reset();
        ResetStuck();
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
        guided = steered = false;
        auto here = mover.Now().at;

        if (counts && course && course->Update(here))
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

        if (counts && wandering && (!wander || (wander->at - here).Length() < Arrived))
        {
            wander = Place::Random(places, here, random);
            if (wander) notice("Next stop: " + wander->name);
            else StopWandering(), notice("There is nowhere to wander to in this land.");
        }

        if (course) status = std::format("{}   {}/{}", course->Of().name, course->Index() + 1, course->Of().points.size());
        else if (wander) status = "To " + wander->name;
    }

    void Navigator::Look(Orders& orders)
    {
        // On a horse, in a scene or in a new place the camera is the game's at once.
        if (!mover.Now().canMove || mover.Arriving()) camera.Stop();
        else camera.Update(mover.Now(), steered, orders);
    }

    void Navigator::Show(Orders& orders) const
    {
        if (guided && settings.showPath)
        {
            // A dot every 3 m.
            auto path = guide.Path(60);
            double left = 0;
            for (size_t i = 1; i < path.size(); i++)
            {
                Vec3 step = path[i] - path[i - 1];
                double length = step.Length();
                for (; left < length; left += 3) orders.dots.push_back(path[i - 1] + step * float(left / length) + Vec3{ 0, 0, 0.15f });
                left -= length;
            }
        }
        if (course || wander)
        {
            orders.goal = course ? course->Next()->at : wander->at;
            orders.label = UnitText::Distance((*orders.goal - mover.Now().at).Flat(), settings.units);
        }
    }

    void Navigator::Steer(const PaceSelector& pace, Orders& orders)
    {
        PrepareMap();
        mover.Walk(pace);
        sidestep.Learn(mover.Now().elapsed, mover.Now().around);
        // The player would see that as a stutter. The script's clock ticks only every 16 ms, so less than two ticks may be nothing.
        if (auto& around = mover.Now().around; around && around->slowest > 20)
            log.Event(std::format("looking around took {:.1f} ms in one frame, for the {}; {} near", around->slowest, around->what, around->walkers.size()));
        Target target;
        if (autopilot) target = Find();
        if (!autopilot) // not else: arriving switches it off
        {
            ResetStuck();
            return; // the player steers
        }

        auto& now = mover.Now();
        auto here = now.at;
        std::optional<Vec3> aim;
        if (target.straight) aim = target.at;
        else
        {
            aim = guide.Next(here, now.heading, target.at, target.heightKnown, settings.walkOn, pace.GameMps());
            guided = aim.has_value();
            if (auto left = guide.Remaining(); guided && target.at && left) status += "   " + UnitText::Distance(*left, settings.units) + " to go";
        }
        if (!aim)
        {
            // Not straight there meanwhile, as that would lead into rivers and off cliffs.
            status = std::format("Autopilot: {}. Steer with the mouse", guide.Problem());
            ResetStuck();
            return;
        }
        status = "Autopilot   " + status;
        if (auto around = Detour(here, *aim, orders)) aim = around;
        Vec3 way = *aim - here;
        bool wasAside = sidestep.Aside();
        if (way.Flat() > 0.3)
        {
            double to = Angle::Of(way.x, way.y), heading = sidestep.Steer(here, to, pace.GameMps());
            mover.Face(heading);
            orders.feel = sidestep.Ask(here, to, way.Flat(), pace.GameMps());
            if (sidestep.Aside() && !wasAside) log.Event("something is in the way: going around it");
        }
        steered = !detour && stuck == 0; // otherwise keep the eyes on the way
        log.Sample([&] {
            return std::format("at {} facing {:.0f}, aim {} {:.1f} m, {}: {}, stuck {}{}, {}", WitcherRun::Show(here), now.heading, WitcherRun::Show(*aim), way.Flat(), Name(pace.Current()),
                mover.Describe(), stuck, detour ? ", on a detour" : sidestep.Aside() ? ", stepping aside" : "", status);
        });
        Unstick(here, *aim, pace);
    }

    Navigator::Target Navigator::Find()
    {
        // The end of the way counts: the place itself may be indoors, or on a roof.
        if (course) return { course->Next()->at, true, !course->Next()->routed };
        if (wander)
        {
            if (guide.AtEnd() && (wander->at - mover.Now().at).Flat() < 40)
            {
                wander = Place::Random(places, mover.Now().at, random);
                notice("Next stop: " + wander->name);
            }
            return { wander->at };
        }
        if (auto& marker = mover.Now().marker)
        {
            double metres = (*marker - mover.Now().at).Flat();
            if (arrivedAt && ((*arrivedAt - *marker).Flat() > 2 || metres > 300)) arrivedAt.reset(); // another marker, or come again
            if (!arrivedAt && (metres < Arrived || (toMarker && guide.AtEnd())))
            {
                arrivedAt = *marker;
                toMarker = false;
                SetAutopilot(false);
                notice(metres < 30 ? "You have arrived." : std::format("The road ends here, {} from your marker.", UnitText::Distance(metres, settings.units)));
                return {};
            }
            if (!arrivedAt)
            {
                toMarker = true;
                status = "To your map marker";
                return { *marker, false }; // a pin on the map does not say how high it is
            }
        }
        toMarker = false;
        status = "Following the road";
        return {};
    }

    // --- getting unstuck -----------------------------------------------------------------

    std::optional<Vec3> Navigator::Detour(const Vec3& here, const Vec3& aim, Orders& orders)
    {
        auto& now = mover.Now();
        sinceAsked += now.elapsed;
        if (askedPath && now.pathId == askedPath)
        {
            askedPath = 0;
            log.Event(std::format("the way around has {} points", now.path.size()));
            if (now.path.size() > 1) detour.emplace(now.path), onDetour = 0;
        }
        if (detour)
        {
            detour->Update(here);
            onDetour += now.elapsed;
            if (detour->Remaining() < 1.5 || detour->OffRoute() > 5 || onDetour > 30) detour.reset();
            else return detour->PointAt(detour->Progress() + 1.8);
        }
        // Beside the way there may be a wall or a fence between us and it.
        bool beside = guided && guide.OffRoute() > 3.5;
        if ((stuck > 0 || beside) && sinceAsked > 4)
        {
            sinceAsked = 0;
            orders.pathTo = guided ? guide.Path(15).back() : aim;
            orders.pathId = askedPath = ++pathsAsked;
        }
        return std::nullopt;
    }

    void Navigator::ResetStuck()
    {
        stuck = 0;
        sinceProgress = 0;
        progressFrom = mover.Now().at;
        sidestep.Reset();
        detour.reset();
        askedPath = 0;
    }

    /// Autopilot only: after about 16 s without getting anywhere, hop a few metres ahead.
    void Navigator::Unstick(const Vec3& here, const Vec3& aim, const PaceSelector& pace)
    {
        sinceProgress += mover.Now().elapsed;
        if (sinceProgress < Check) return;
        // The slowest belt speed covers little in that time, so judge by the pace.
        bool moved = (here - progressFrom).Flat() > Check * pace.GameMps() * 0.25;
        sinceProgress = 0;
        progressFrom = here;
        stuck = moved ? 0 : stuck + 1;
        if (stuck > 0) log.Event(std::format("not getting anywhere ({} of {})", stuck, Hop));
        if (stuck < Hop) return;
        ResetStuck();
        // Only along the way: anywhere else there may be no ground.
        if (!guided) return;
        Vec3 hop = guide.Path(6).back(), on = aim - here;
        mover.Teleport(hop, on.Flat() > 0.3 ? Angle::Of(on.x, on.y) : mover.Now().heading);
        guide.Replan();
        log.Event("hopped to " + WitcherRun::Show(hop));
        progressFrom = hop;
    }
}

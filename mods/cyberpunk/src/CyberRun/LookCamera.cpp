#include "LookCamera.h"

namespace CyberRun
{
    static constexpr double Furthest = 85; // degrees to a side
    static constexpr double Keep = 6; // seconds that an answer about the view is good for

    void LookCamera::Stop()
    {
        look.Stop();
        steady.Stop();
        from.reset();
        logged.clear();
    }

    void LookCamera::Update(const GameState& state, bool steered, bool clear, double speed, Orders& orders)
    {
        bool active = settings.lookAround && clear && !failed;
        look.every = settings.lookEvery, look.hold = settings.lookHold, look.sideAngle = settings.lookSideAngle, look.upAngle = settings.lookUpAngle;
        look.sights = active && settings.lookAtSights ? Sight::All() : std::span<const Sight>();
        look.eye = state.at + Vec3{ 0, 0, 1.7f };
        look.inView = [this](const Sight& s) { auto v = views.find(&s); return v != views.end() && v->second.clear && v->second.age < Keep; };

        // Glances start from the steady view, not from the body, which may step aside for someone at any time.
        double calm = steady.Update(state.elapsed, state.heading, settings.smoothCamera && steered && !failed), ahead = state.heading + calm;
        if (active) AskForView(state, ahead, orders);
        auto aim = look.Update(state.elapsed, ahead, active, state.looked);
        orders.lookSide = std::clamp(calm + aim.side, -Furthest, Furthest), orders.lookUp = aim.up;
        // Only while the body does not turn, as a turning walker is not yet going where the body faces.
        if (active && std::abs(calm) < 10) CheckWay(state, speed, orders.lookSide);
        else from.reset();

        std::string now = !active ? "" : state.looked ? "the player moves the camera" : look.Target() ? "looking at " + std::string(look.Target()->name) : std::abs(aim.side) > 20 ? "looking aside" : aim.up > 10 ? "looking up" : "";
        if (now != logged && !now.empty()) log(now);
        if (std::abs(aim.side) < 1 || !now.empty()) logged = now;
    }

    void LookCamera::AskForView(const GameState& state, double ahead, Orders& orders)
    {
        if (asked && state.seeId == asks)
        {
            views[asked] = { state.seeMissing <= asked->radius, 0 };
            asked = nullptr;
        }
        for (auto& [sight, view] : views) view.age += state.elapsed;
        sinceAsk += state.elapsed;
        if (sinceAsk < 0.3) return;
        sinceAsk = 0;
        // The one we have known nothing about for the longest time.
        double oldest = 2;
        const Sight* next = nullptr;
        for (auto& s : look.sights)
            if (look.Weight(s, ahead) > 0)
                if (double age = views[&s].age; age > oldest) oldest = age, next = &s;
        if (!next) return;
        asked = next;
        orders.see = next->at;
        orders.seeId = ++asks;
    }

    /// If the game walks where the camera looks, glancing would lead into the traffic. Then it is switched off.
    void LookCamera::CheckWay(const GameState& state, double speed, double side)
    {
        if (std::abs(side) < 25 || speed < 0.3 || (from && std::abs(Angle::Difference(state.heading, facing)) > 8))
        {
            from.reset();
            return;
        }
        if (!from) from = state.at, watched = 0, facing = state.heading;
        watched += state.elapsed;
        Vec3 way = state.at - *from;
        if (watched < 0.8 || way.Flat() < 0.4) return;
        double off = Angle::Difference(Angle::Of(way.x, way.y), state.heading);
        log(std::format("looks {:.0f} aside, the camera {:.0f}, walks {:.0f} aside", side, Angle::Difference(state.camera, state.heading), off));
        astray = off / side > 0.5 && off / side < 1.5 ? astray + 1 : 0;
        from.reset();
        if (astray < 2) return;
        failed = true;
        notice("Looking around is off: the game walks where the camera looks. See autopilot.log");
    }
}

#include "LookCamera.h"

namespace WitcherRun
{
    static constexpr double Keep = 6;      // seconds that an answer about the view is good for
    static constexpr double HandsOff = 4;  // seconds that the camera is the player's after moving it
    static constexpr double Level = -8;    // degrees: the camera looks slightly down at Geralt

    void LookCamera::Stop()
    {
        look.Stop();
        behind.reset();
        logged.clear();
        sinceRaised = 1e9;
    }

    void LookCamera::Update(const GameState& state, bool steered, Orders& orders)
    {
        sinceLooked = state.looked ? 0 : sinceLooked + state.elapsed;
        bool mine = steered && sinceLooked > HandsOff, glance = settings.lookAround && steered;
        look.every = settings.lookEvery, look.hold = settings.lookHold, look.sideAngle = settings.lookSideAngle, look.upAngle = settings.lookUpAngle;
        look.sights = glance && settings.lookAtSights ? std::span<const Sight>(sights) : std::span<const Sight>();
        look.eye = state.at + Vec3{ 0, 0, 1.7f };
        look.inView = [this](const Sight& s) { auto v = views.find(&s); return v != views.end() && v->second.clear && v->second.age < Keep; };
        if (glance) AskForView(state, orders);
        auto aim = look.Update(state.elapsed, state.heading, glance, state.looked);

        if (!mine) behind.reset(), sinceRaised = 1e9;
        else if (settings.cameraFollows || settings.lookAround)
        {
            // From wherever the camera is, gently, and more slowly than Geralt turns.
            if (!behind) behind = state.camera - aim.side;
            behind = *behind + Angle::Difference(state.heading, *behind) * std::min(1.0, state.elapsed * 1.5);
            auto& view = orders.view.emplace();
            view.heading = Angle::Difference(*behind + aim.side, 0);
            // The player's own height, except for a glance up and the way back from it.
            sinceRaised = aim.up > 0.05 ? 0 : sinceRaised + state.elapsed;
            if (sinceRaised < 3) view.up = Level + aim.up;
        }

        std::string now = !glance ? "" : state.looked ? "the player moves the camera" : look.Target() ? "looking at " + look.Target()->name : std::abs(aim.side) > 20 ? "looking aside" : "";
        if (now != logged && !now.empty()) log(now);
        if (std::abs(aim.side) < 1 || !now.empty()) logged = now;
    }

    void LookCamera::AskForView(const GameState& state, Orders& orders)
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
            if (look.Weight(s, state.heading) > 0)
                if (double age = views[&s].age; age > oldest) oldest = age, next = &s;
        if (!next) return;
        asked = next;
        orders.see = next->at;
        orders.seeId = ++asks;
    }
}

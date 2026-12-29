#include "Mover.h"

namespace WitcherRun
{
    void Mover::Begin(const GameState& state)
    {
        now = state;
        wanted.reset(), face.reset(), jump.reset();
        if (last && now.elapsed > 0.0005)
        {
            double fresh = (now.at - *last).Flat() / now.elapsed;
            if (fresh < 40) speed += (fresh - speed) * std::min(1.0, now.elapsed * 8);
        }
        last = now.at;

        if (!arriving) return;
        // The ground may load later than Geralt, who then falls through where it will be.
        sinceJump += now.elapsed, sinceArrival += now.elapsed;
        bool there = (now.at - arriving->at).Flat() < 5 && std::abs(now.at.z - arriving->at.z) < 2.5;
        if ((there && sinceArrival > 2) || sinceArrival > 20) arriving.reset();
        else if (!there && sinceJump > 1) jump = arriving, sinceJump = 0;
    }

    void Mover::Teleport(const Vec3& at, double heading)
    {
        arriving = jump = Orders::Jump{ at + Vec3{ 0, 0, 0.2f }, heading };
        sinceJump = sinceArrival = 0;
        last.reset();
    }

    void Mover::Walk(const PaceSelector& pace)
    {
        wanted = pace.GameMps();
        gait = pace.Current();
    }

    void Mover::Finish(Orders& orders)
    {
        orders.jump = jump;
        if (!wanted)
        {
            keeper.Reset();
            sinceRate = 1;
            return;
        }
        // A sprint starts late, and does not start at all indoors: then he runs, faster.
        Gait shown = gait == Gait::Sprint && !now.sprinting ? Gait::Jog : gait;
        double fresh = keeper.Update(now.elapsed, shown, *wanted, now.rate, speed);
        // Small changes now and then are enough, and do not show.
        sinceRate += now.elapsed;
        if (std::abs(fresh - rate) > 0.15 || (sinceRate > 0.1 && std::abs(fresh - rate) > 0.004)) rate = fresh, sinceRate = 0;
        using enum Orders::Go::Kind;
        orders.go = Orders::Go{ gait == Gait::Walk ? Orders::Go::Kind::Walk : gait == Gait::Jog ? Run : Sprint, rate, face };
        orders.rested = settings.neverTired;
    }

    std::string Mover::Describe() const
    {
        return std::format("wants {:.2f} m/s, moves {:.2f}, x{:.2f}, {:.2f} m/s by itself{}", wanted.value_or(0), speed, now.rate, keeper.Own(gait), now.sprinting ? ", sprinting" : "");
    }
}

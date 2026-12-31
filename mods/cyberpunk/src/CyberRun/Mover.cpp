#include "Mover.h"

namespace CyberRun
{
    void Mover::Begin(const GameState& state)
    {
        now = state;
        wanted.reset(), face.reset(), jump.reset();
        sprint = false;
        if (last && now.elapsed > 0.0005)
        {
            double fresh = (now.at - *last).Flat() / now.elapsed;
            if (fresh < 40) speed += (fresh - speed) * std::min(1.0, now.elapsed * 8);
        }
        last = now.at;

        if (!arriving) return;
        // The ground may load later than the player, who then falls through where it will be.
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
        sprint = pace.Current() == Gait::Sprint;
    }

    void Mover::Finish(Orders& orders)
    {
        orders.jump = jump;
        reaction.Update(now.elapsed, now.heading, speed, wanted && face);
        if (!wanted)
        {
            input.Hold(0, 0);
            keeper.Reset(), sprintKey.Reset(), steering.Pause();
            add = 0, sinceAdd = 1;
            return;
        }
        bool sprintDown = sprintKey.Update(now.elapsed, sprint, now.sprinting);
        bool letGo = sprintKey.Pause() || reaction.LetGo();
        input.Hold(letGo ? 0 : settings.forwardKey, sprintDown && !reaction.LetGo() ? settings.sprintKey : 0);
        double fresh = keeper.Update(now.elapsed, *wanted, now.topSpeed, now.added, speed);
        // Each change makes the game work out the character's speed again, so not more often than it helps.
        sinceAdd += now.elapsed;
        if (std::abs(fresh - add) > 0.5 || (sinceAdd > 0.1 && std::abs(fresh - add) > 0.02)) add = fresh, sinceAdd = 0;
        orders.add = add;
        orders.rested = settings.neverTired;
        double probe = reaction.Probe();
        if (face && probe != 0 && std::abs(Angle::Difference(*face, now.heading)) < 3) *face += probe;
        if (face && (!reaction.Deaf() || probe != 0)) input.Turn(steering.Update(now.elapsed, now.heading, *face));
        else steering.Pause();
    }

    std::string Mover::Describe() const
    {
        return std::format("wants {:.2f} m/s, moves {:.2f}, top {:.2f} with {:+.2f}, x{:.2f}, {:.4f} degrees a count{}", wanted.value_or(0), speed, now.topSpeed, now.added, keeper.Correction(),
            steering.DegreesPerCount(), now.sprinting ? ", sprinting" : "");
    }
}

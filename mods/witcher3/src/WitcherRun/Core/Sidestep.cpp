#include "Core/Sidestep.h"

namespace WitcherRun
{
    static constexpr double Every = 2;       // seconds between questions. More often made the game slower
    static constexpr double Takes = 0.5;     // seconds until the answer: the script looks a little in each frame
    static constexpr double Ahead = 3;       // seconds that we look ahead
    static constexpr double Own = 0.4, Room = 0.3; // metres: Geralt's radius, and what to leave between him and others
    static constexpr double Most = 80, Step = 10;  // degrees aside
    static constexpr double Stale = 2 * Every; // seconds
    static constexpr double Patience = 8, Rest = 6; // seconds aside without a break: then this leads nowhere, so go straight for a while

    void Sidestep::Learn(double seconds, const std::optional<Surroundings>& found)
    {
        elapsed = seconds;
        sinceAsked += seconds, sinceFound += seconds, sinceTurn += seconds;
        givenUp = std::max(0.0, givenUp - seconds);
        for (auto& [id, k] : known) k.age += seconds, k.fresh = false;
        if (found)
        {
            sinceFound = 0, waiting = false;
            free = found->free, freeHeading = askedHeading, freeFrom = askedFrom, freeReach = askedReach;
            for (auto& w : found->walkers)
            {
                auto [it, isNew] = known.try_emplace(w.id, Known{ w, {}, 0, true });
                auto& k = it->second;
                if (w.velocity) k.velocity = *w.velocity;
                else if (!isNew && k.age > 0.02)
                {
                    Vec3 moves = (w.at - k.walker.at) * float(1 / k.age);
                    if (moves.Flat() > 15) moves = {}; // it was put elsewhere
                    k.velocity = k.velocity * 0.4f + moves * 0.6f;
                }
                k.walker = w, k.age = 0, k.fresh = true;
            }
            std::erase_if(known, [](auto& k) { return !k.second.fresh; });
        }
        if (sinceFound > Stale) known.clear(), free.clear();
    }

    std::optional<Sidestep::Question> Sidestep::Ask(const Vec3& here, double heading, double metres, double speed)
    {
        // Not further than the point on the way that we walk to: behind it the way may turn.
        careFor = std::clamp(metres, 1.0, 1.5 + std::min(speed, 8.0) * 0.6);
        if (sinceAsked < (waiting ? Stale : Every)) return std::nullopt; // no answer may ever come, if a game was loaded
        sinceAsked = 0, waiting = true;
        // It has to do until the next answer, and we walk on meanwhile.
        askedHeading = heading, askedFrom = here, askedReach = std::min(careFor + speed * (Every + Takes), 20.0);
        return Question{ heading, askedReach, std::clamp(speed * (Ahead + Every) + 3, 8.0, 30.0) };
    }

    bool Sidestep::Blocked(const Vec3& at) const
    {
        Vec3 way = at - freeFrom;
        double metres = way.Flat();
        if (metres < 0.3 || metres > freeReach) return false;
        long i = std::lround(Angle::Difference(Angle::Of(way.x, way.y), freeHeading) / Surroundings::Apart) + Surroundings::Rays / 2;
        return i >= 0 && i < Surroundings::Rays && metres > free[size_t(i)] * freeReach;
    }

    double Sidestep::Cost(const Vec3& here, double heading, double speed) const
    {
        double cost = 0, vx = std::sin(Angle::Rad(heading)) * speed, vy = std::cos(Angle::Rad(heading)) * speed;
        for (auto& [id, k] : known)
        {
            // Where it is by now, and how near we get if both go on like this.
            Vec3 way = k.walker.at + k.velocity * float(k.age) - here;
            if (std::abs(way.z) > 1.8) continue; // on a bridge, or below it
            double rx = k.velocity.x - vx, ry = k.velocity.y - vy, fast = rx * rx + ry * ry, need = Own + k.walker.radius + Room;
            double when = fast < 1e-6 ? 0 : std::clamp(-(way.x * rx + way.y * ry) / fast, 0.0, Ahead);
            if (when <= 0) continue; // we part
            double gap = std::hypot(way.x + rx * when, way.y + ry * when);
            if (gap < need) cost += (1 + 2 * (need - gap) / need) * (1 - 0.5 * when / Ahead);
        }
        if (free.size() == Surroundings::Rays)
        {
            Vec3 way{ float(std::sin(Angle::Rad(heading))), float(std::cos(Angle::Rad(heading))), 0 };
            for (double metres = 0.5; metres <= careFor; metres += 0.5)
                if (Blocked(here + way * float(metres)))
                {
                    cost += 1.5 - metres / careFor;
                    break;
                }
        }
        return cost;
    }

    double Sidestep::Steer(const Vec3& here, double wanted, double speed)
    {
        double best = 0;
        if (givenUp <= 0)
        {
            if (sinceTurn > 1) side = 0;
            double least = 1e9;
            for (double offset = -Most; offset <= Most; offset += Step)
            {
                int to = offset > 0 ? 1 : offset < 0 ? -1 : 0;
                // Not to one side now and to the other next. If both are as good, to the right.
                double cost = Cost(here, wanted + offset, speed) + std::abs(offset) / 90 + (side && to == -side ? 0.3 : 0) + (to < 0 ? 0.01 : 0);
                if (cost < least) least = cost, best = offset;
            }
        }
        aside = best != 0;
        if (aside) side = best > 0 ? 1 : -1, sinceTurn = 0, turned += elapsed;
        else turned = std::max(0.0, turned - 2 * elapsed);
        if (turned > Patience) turned = 0, givenUp = Rest, side = 0;
        turn += (best - turn) * std::min(1.0, elapsed * 8);
        if (!aside && std::abs(turn) < 0.5) turn = 0;
        return wanted + turn;
    }
}

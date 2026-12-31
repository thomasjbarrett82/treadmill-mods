#include "Core/Sidestep.h"

namespace CyberRun
{
    static constexpr double Every = 0.5, NoAnswer = 3; // seconds between questions, and until we ask again without an answer
    static constexpr double Takes = 0.4;           // seconds until the answer
    static constexpr double Need = 0.75;           // metres to keep from the middle of V to anything
    static constexpr double OneThing = 3;          // metres
    static constexpr double Most = 90, Step = 10;  // degrees aside
    static constexpr double Remember = 4;          // seconds
    static constexpr double SameSide = 2;          // seconds that the last side is kept
    static constexpr double Patience = 25, Rest = 6; // metres aside without a break: then this leads nowhere, so go straight for some seconds
    static constexpr double Ahead = 3;             // seconds that we look ahead for people
    static constexpr double Apart = 1.1;           // metres from the middle of V to the middle of someone else
    static constexpr double MostForPeople = 50;    // degrees. Rather brush against someone than step into the road
    static constexpr double Driving = 7;           // metres per second: faster than this they sit in a car

    bool Sidestep::Gone(const Vec3& at, const Surroundings& seen) const
    {
        Vec3 way = at - askedFrom;
        double metres = way.Flat(), ray = Angle::Difference(Angle::Of(way.x, way.y), askedHeading) / Surroundings::Apart + Surroundings::Rays / 2;
        if (seen.free.size() != Surroundings::Rays || metres > askedReach || ray < 0 || ray > Surroundings::Rays - 1) return false;
        // It may be between two rays, so both must go past it.
        auto past = [&](double i) { return seen.free[size_t(i)] * askedReach > metres + 0.5; };
        return past(std::floor(ray)) && past(std::ceil(ray));
    }

    void Sidestep::Learn(double seconds, const std::optional<Surroundings>& found)
    {
        elapsed = seconds;
        sinceAsked += seconds, sinceTurn += seconds;
        givenUp = std::max(0.0, givenUp - seconds);
        for (auto& s : spots) s.age += seconds;
        for (auto& [id, p] : people) p.age += seconds, p.fresh = false;
        if (found && waiting)
        {
            waiting = false;
            std::erase_if(spots, [&](const Spot& s) { return Gone(s.at, *found); });
            for (size_t i = 0; i < found->hits.size(); i++)
            {
                Vec3 at = found->hits[i], back = i ? found->hits[i - 1] - at : Vec3{};
                spots.push_back({ at });
                // Far away the rays are wide apart. What two of them hit side by side is one thing, without a gap to walk through.
                if (double gap = back.Flat(); gap < OneThing)
                    for (double d = 0.5; d < gap; d += 0.5) spots.push_back({ at + back * float(d / gap) });
            }
            for (auto& w : found->people)
            {
                auto [it, isNew] = people.try_emplace(w.id, Known{ w.at });
                auto& p = it->second;
                if (!isNew && p.age > 0.02)
                {
                    Vec3 moves = (w.at - p.at) * float(1 / p.age);
                    if (moves.Flat() > 40) moves = {}; // put elsewhere
                    p.velocity = p.velocity * 0.3f + moves * 0.7f;
                }
                p.at = w.at, p.age = 0, p.fresh = true;
            }
            std::erase_if(people, [](auto& p) { return !p.second.fresh; });
        }
        std::erase_if(people, [](auto& p) { return p.second.age > Remember; });
        std::erase_if(spots, [](const Spot& s) { return s.age > Remember; });
    }

    std::optional<Sidestep::Question> Sidestep::Ask(const Vec3& here, double heading, double metres, double speed)
    {
        // Time enough to turn, but not much further than the point on the way that we walk to: behind it the way may turn.
        careFor = std::clamp(metres * 1.6, 1.5, 1.8 + std::min(speed, 8.0));
        if (sinceAsked < (waiting ? NoAnswer : Every)) return std::nullopt; // no answer may ever come, if a game was loaded
        sinceAsked = 0, waiting = true;
        // It has to do until the next answer, and we walk on meanwhile.
        askedHeading = heading, askedFrom = here, askedReach = std::min(careFor + 1 + speed * (Every + Takes), 11.0);
        return Question{ heading, askedReach, std::clamp(speed * (Ahead + Every) + 3, 8.0, 30.0) };
    }

    double Sidestep::Cost(const Vec3& here, double heading) const
    {
        double nearest = careFor, need = Need, dx = std::sin(Angle::Rad(heading)), dy = std::cos(Angle::Rad(heading));
        // If we are nearer than that already, walking along it is still good.
        for (auto& s : spots) need = std::min(need, std::max((s.at - here).Flat() * 0.9, 0.1));
        for (auto& s : spots)
        {
            Vec3 way = s.at - here;
            if (std::abs(way.z) > 1.8) continue; // on a bridge, or below it
            double along = way.x * dx + way.y * dy, beside = std::abs(way.x * dy - way.y * dx);
            if (along > 0.05 && beside < need) nearest = std::min(nearest, along);
        }
        return nearest < careFor ? 1.6 - nearest / careFor : 0;
    }

    double Sidestep::Crowd(const Vec3& here, double heading, double speed) const
    {
        double cost = 0, vx = std::sin(Angle::Rad(heading)) * speed, vy = std::cos(Angle::Rad(heading)) * speed;
        for (auto& [id, p] : people)
        {
            // Where they are by now, and how near we get if both go on like this.
            Vec3 way = p.at + p.velocity * float(p.age) - here;
            if (std::abs(way.z) > 1.8 || p.velocity.Flat() > Driving) continue;
            double rx = p.velocity.x - vx, ry = p.velocity.y - vy, fast = rx * rx + ry * ry;
            double when = fast < 1e-6 ? 0 : std::clamp(-(way.x * rx + way.y * ry) / fast, 0.0, Ahead);
            if (when <= 0) continue; // we part
            double gap = std::hypot(way.x + rx * when, way.y + ry * when);
            if (gap < Apart) cost += (1 + 2 * (Apart - gap) / Apart) * (1 - 0.5 * when / Ahead);
        }
        return cost;
    }

    double Sidestep::Steer(const Vec3& here, double wanted, double speed)
    {
        double best = 0;
        bool things = givenUp <= 0 && !spots.empty();
        double ahead = things ? Cost(here, wanted) : 0, crowd = Crowd(here, wanted, speed);
        if (things || crowd > 0)
        {
            if (sinceTurn > SameSide) side = 0;
            double least = 1e9;
            for (double offset = -Most; offset <= Most; offset += Step)
            {
                int to = offset > 0 ? 1 : offset < 0 ? -1 : 0;
                // Not to one side now and to the other next. If both are as good, to the right.
                double met = Crowd(here, wanted + offset, speed);
                if (std::abs(offset) > MostForPeople) met = std::max(met, crowd);
                double cost = (things ? Cost(here, wanted + offset) : 0) + met + std::abs(offset) / 180 + (side && to == -side ? 0.5 : 0) + (to < 0 ? 0.01 : 0);
                if (cost < least) least = cost, best = offset;
            }
        }
        aside = best != 0;
        forPeople = aside && ahead == 0 && crowd > 0;
        if (aside) side = best > 0 ? 1 : -1, sinceTurn = 0;
        // Passing people leads on all the same, however many there are.
        if (aside && !forPeople) turned += elapsed * speed;
        else turned = std::max(0.0, turned - 2 * elapsed * speed);
        if (turned > Patience) turned = 0, givenUp = Rest, side = 0;
        turn += (best - turn) * std::min(1.0, elapsed * 8);
        if (!aside && std::abs(turn) < 0.5) turn = 0;
        return wanted + turn;
    }
}

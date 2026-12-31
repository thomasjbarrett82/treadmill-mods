#include "Core/LookAround.h"

namespace WitcherRun
{
    static constexpr double GlideSeconds = 1.6, BackSeconds = 0.35;
    /// Sights may be further to the side than an ordinary glance, but not over the shoulder.
    static constexpr double SightSide = 70, SightUp = 35;
    static constexpr double Turning = 15, Steady = 8;
    static constexpr double Settle = 3; // seconds of walking before the first glance after a break

    /// A critically damped spring: starts and stops gently, never overshoots.
    static void Glide(double& value, double& speed, double goal, double elapsed, double seconds = GlideSeconds)
    {
        double w = 2 / seconds, offset = value - goal, fade = std::exp(-w * elapsed);
        double push = (speed + w * offset) * elapsed;
        speed = (speed - w * push) * fade;
        value = goal + (offset + push) * fade;
    }

    void LookAround::Stop()
    {
        LookAhead();
        running = false;
        now = {}, sideSpeed = upSpeed = 0;
    }

    LookAround::Aim LookAround::Update(double elapsed, double walker, bool active, bool userIsLooking)
    {
        if (!active || userIsLooking)
        {
            LookAhead();
            running = false;
            if (userIsLooking) time = 0;
        }
        else if (!running && now.side == 0 && now.up == 0) // back in line first
        {
            running = true;
            // The wait goes on after a stop or a detour. Otherwise there is hardly ever a glance in a busy street.
            time = std::min(time, every - Settle), body = walker, bodySpeed = 0;
        }
        if (!running)
        {
            // The mouse turns the body, so the view must be in line with it again.
            Glide(now.side, sideSpeed, 0, elapsed, BackSeconds);
            Glide(now.up, upSpeed, 0, elapsed, BackSeconds);
            if (std::abs(now.side) < 0.1 && std::abs(now.up) < 0.1) now = {}, sideSpeed = upSpeed = 0;
            return now;
        }

        time += elapsed;
        Glide(body, bodySpeed, body + Angle::Difference(walker, body), elapsed);
        double turning = std::abs(Angle::Difference(walker, body));

        // Glancing and turning a corner at once is too much movement: the corner comes first.
        if (!glancing && time >= every && turning < Steady) Glance(walker);
        else if (glancing && (time >= TurnSeconds + hold || turning > Turning)) LookAhead(); // time runs on: every is from glance to glance

        if (target)
        {
            // Keep looking at it while walking by, until it is too far behind.
            auto [toSide, toUp] = Direction(*target, walker);
            if (std::abs(toSide) > SightSide + 10) LookAhead();
            else side = toSide, up = toUp;
        }
        Glide(now.side, sideSpeed, side, elapsed);
        Glide(now.up, upSpeed, up, elapsed);
        return now;
    }

    void LookAround::Glance(double walker)
    {
        glancing = true, time = 0;
        // An ordinary glance weighs 1. The more there is to see, the more often it is a sight.
        std::vector<std::pair<const Sight*, double>> choices;
        double total = 0;
        for (auto& s : sights)
            if (double w = Weight(s, walker); w > 0 && inView(s)) choices.emplace_back(&s, w), total += w;
        double pick = std::uniform_real_distribution(0.0, 1 + total)(random) - 1;
        if (pick >= 0)
            for (auto [sight, weight] : choices)
            {
                if ((pick -= weight) >= 0) continue;
                target = sight;
                seen.push_back(sight);
                if (seen.size() > 3) seen.pop_front();
                return;
            }
        unsigned way = random() % 3;
        side = way == 0 ? sideAngle : way == 1 ? -sideAngle : 0;
        up = way == 2 ? upAngle : 0;
    }

    double LookAround::Weight(const Sight& s, double walker) const
    {
        double distance = (s.at - eye).Flat();
        if (distance >= s.range || distance < std::max(15.0, s.radius)) return 0;
        auto [toSide, toUp] = Direction(s, walker);
        if (std::abs(toSide) > SightSide || (std::abs(toSide) < 10 && toUp < 10)) return 0; // out of reach, or already ahead
        return s.appeal * (1 - 0.7 * distance / s.range) * (std::ranges::contains(seen, &s) ? 0.15 : 1);
    }

    std::pair<double, double> LookAround::Direction(const Sight& s, double walker) const
    {
        Vec3 to = s.at - eye;
        double rise = Angle::Deg(std::atan2(to.z, std::max(to.Flat(), 1.0)));
        return { Angle::Difference(Angle::Of(to.x, to.y), walker), std::clamp(rise, -15.0, SightUp) };
    }
}

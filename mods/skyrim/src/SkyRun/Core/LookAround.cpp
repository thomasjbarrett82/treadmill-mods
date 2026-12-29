#include "Core/LookAround.h"

namespace SkyRun
{
    static constexpr double GlideSeconds = 1.6;
    /// Sights may be further to the side than an ordinary glance, but not over the shoulder.
    static constexpr double SightSide = 70, SightUp = 35;
    static constexpr double Turning = 15, Steady = 8;

    /// A critically damped spring: starts and stops gently, never overshoots.
    static void Glide(double& value, double& speed, double goal, double elapsed)
    {
        double w = 2 / GlideSeconds, offset = value - goal, fade = std::exp(-w * elapsed);
        double push = (speed + w * offset) * elapsed;
        speed = (speed - w * push) * fade;
        value = goal + (offset + push) * fade;
    }

    std::optional<LookAround::Aim> LookAround::Update(double elapsed, double walker, Aim camera, bool userIsLooking)
    {
        if (userIsLooking) yielded = true, running = false, time = 0, target = nullptr;
        time += elapsed;
        if (yielded && time < Wait()) return std::nullopt;
        if (!running)
        {
            // Start from wherever the camera is, so that it never jumps.
            heading = camera.heading, pitch = camera.pitch, body = walker;
            headingSpeed = pitchSpeed = bodySpeed = 0;
            // After the user's turn the wait is already over, so glance at once.
            time = yielded ? every : 0;
            running = true, yielded = false;
            LookAhead();
        }
        Glide(body, bodySpeed, body + Angle::Difference(walker, body), elapsed);
        double turning = std::abs(Angle::Difference(walker, body));

        // Glancing and turning a corner at once is too much movement: the corner comes first.
        if (glances && !glancing && time >= every && turning < Steady) Glance(walker);
        else if (glancing && (!glances || time >= TurnSeconds + hold || turning > Turning)) LookAhead(); // time runs on: every is from glance to glance

        if (target)
        {
            // Keep looking at it while walking by, until it is too far behind.
            auto [toSide, toUp] = Direction(*target, walker);
            if (std::abs(toSide) > SightSide + 20) LookAhead();
            else side = toSide, up = toUp;
        }

        // Following the compass heading smoothly also softens the walker's own turns.
        Glide(heading, headingSpeed, heading + Angle::Difference(walker + side, heading), elapsed);
        Glide(pitch, pitchSpeed, up, elapsed);
        return Aim{ heading, pitch };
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
        double distance = (s.at - eye).Flat() / UnitsPerMetre;
        if (distance >= s.range || distance < 15) return 0;
        auto [toSide, toUp] = Direction(s, walker);
        if (std::abs(toSide) > SightSide || (std::abs(toSide) < 10 && toUp < 10)) return 0; // out of reach, or already ahead
        return s.appeal * (1 - 0.7 * distance / s.range) * (std::ranges::contains(seen, &s) ? 0.15 : 1);
    }

    std::pair<double, double> LookAround::Direction(const Sight& s, double walker) const
    {
        Vec3 to = s.at - eye;
        double rise = Angle::Deg(std::atan2(to.z, std::max(to.Flat(), UnitsPerMetre)));
        return { Angle::Difference(Angle::Of(to.x, to.y), walker), std::clamp(rise, -15.0, SightUp) };
    }
}

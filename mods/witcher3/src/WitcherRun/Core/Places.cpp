#include "Core/Places.h"

namespace WitcherRun
{
    static constexpr double Here = 300, Near = 2000; // metres

    const Place* Place::Random(std::span<const Place> places, const Vec3& here, std::mt19937& random)
    {
        std::vector<const Place*> near;
        const Place* nearest = nullptr;
        double best = 1e30;
        for (auto& p : places)
        {
            double metres = (p.at - here).Flat();
            if (metres < Here) continue;
            if (metres < Near) near.push_back(&p);
            if (metres < best) best = metres, nearest = &p;
        }
        return near.empty() ? nearest : near[random() % near.size()];
    }

    std::vector<Sight> Sight::Of(std::span<const Place> places)
    {
        std::vector<Sight> all;
        // The sign itself is small, so look at what stands around it.
        for (auto& p : places) all.push_back({ p.name, p.at + Vec3{ 0, 0, 4 }, 120, 12, 1.5 });
        return all;
    }
}

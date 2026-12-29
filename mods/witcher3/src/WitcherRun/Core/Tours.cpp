#include "Core/Tours.h"

#include <set>

namespace WitcherRun
{
    static constexpr double NoStop = 250, Longest = 3000; // metres from one place to the next as the crow flies
    static constexpr double Detour = 2.5;                 // a way that is so much longer is around a lake or a mountain
    static constexpr int OfEach = 5;

    std::vector<Course> Tours(const std::string& world, const std::vector<Place>& all, const WalkMap& map, const std::atomic<bool>& cancel)
    {
        struct Stop { const Place* place; int point; };
        std::vector<Stop> stops;
        std::set<std::string> names;
        for (auto& p : all)
            if (int point = map.Nearest(p.at, 40); point != WalkMap::None && names.insert(p.name).second) stops.push_back({ &p, point });
        std::ranges::sort(stops, {}, [](const Stop& s) { return s.place->name; });

        // Each way is needed more than once.
        std::map<std::pair<int, int>, double> known;
        auto way = [&](const Stop& a, const Stop& b) {
            auto [found, isNew] = known.try_emplace({ std::min(a.point, b.point), std::max(a.point, b.point) }, 1e9);
            if (isNew)
            {
                auto points = map.Find(a.point, b.point, true, cancel);
                double metres = 0;
                for (size_t i = 1; i < points.size(); i++) metres += (map.At(points[i]) - map.At(points[i - 1])).Flat();
                if (!points.empty()) found->second = metres;
            }
            return found->second;
        };

        std::vector<Course> tours;
        for (double wanted : { 2000.0, 5000.0, 10000.0 })
        {
            // Begin far from where the others began.
            std::vector<const Stop*> begun;
            std::set<const Stop*> tried;
            for (int made = 0; made < OfEach;)
            {
                const Stop* start = nullptr;
                double farthest = -1;
                for (auto& s : stops)
                {
                    double nearest = 1e9;
                    for (auto b : begun) nearest = std::min(nearest, (b->place->at - s.place->at).Flat());
                    if (!tried.contains(&s) && nearest > farthest) farthest = nearest, start = &s;
                }
                if (!start) break;
                tried.insert(start);

                std::vector<const Stop*> line{ start };
                double gone = 0;
                while (gone < wanted * 0.8)
                {
                    if (cancel) return {};
                    std::vector<std::pair<double, const Stop*>> next;
                    for (auto& s : stops)
                    {
                        double metres = (s.place->at - line.back()->place->at).Flat();
                        if (metres > NoStop && metres < Longest && !std::ranges::contains(line, &s) && map.Connected(s.point, start->point)) next.emplace_back(metres, &s);
                    }
                    std::ranges::sort(next, {}, [](auto& n) { return n.first; });
                    const Stop* chosen = nullptr;
                    for (size_t i = 0; i < next.size() && i < 4 && !chosen; i++)
                        if (double metres = way(*line.back(), *next[i].second); metres < next[i].first * Detour && gone + metres < wanted * 1.3) chosen = next[i].second, gone += metres;
                    if (!chosen) break;
                    line.push_back(chosen);
                }
                if (gone < wanted * 0.8) continue;

                Course course;
                course.name = std::format("{:.0f} km: {} to {}", wanted / 1000, start->place->name, line.back()->place->name);
                course.world = world;
                course.start = start->place->at;
                for (size_t i = 1; i < line.size(); i++) course.points.push_back({ line[i]->place->at });
                course.description = std::format("{:.1f} km along the roads", gone / 1000);
                for (size_t i = 1; i + 1 < line.size(); i++) course.description += (i == 1 ? ", past " : ", ") + line[i]->place->name;
                course.description += ".";
                tours.push_back(std::move(course));
                begun.push_back(start);
                made++;
            }
        }
        return tours;
    }
}

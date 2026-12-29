#include "Core/SpeedTest.h"

namespace SkyRun
{
    static constexpr double Settle = 2, Measure = 3, Slow = 0.6;
    struct Step { Gait gait; double rate; };
    static constexpr Step Steps[] = {
        { Gait::Walk, 1 }, { Gait::Walk, Slow }, { Gait::Jog, 1 }, { Gait::Jog, Slow }, { Gait::Sprint, 1 }, { Gait::Sprint, Slow },
    };

    static const Step& At(size_t i) { return Steps[std::min(i, std::size(Steps) - 1)]; }
    Gait SpeedTest::CurrentGait() const { return At(speeds.size()).gait; }
    double SpeedTest::Rate() const { return At(speeds.size()).rate; }
    std::string SpeedTest::Progress() const { return std::format("{} of {}", std::min(speeds.size() + 1, std::size(Steps)), std::size(Steps)); }

    void SpeedTest::Update(double elapsed, double x, double y)
    {
        if (Done()) return;
        if (begun && time >= Settle) units += std::hypot(x - lastX, y - lastY);
        begun = true;
        lastX = x, lastY = y;
        time += elapsed;
        if (time < Settle + Measure) return;
        speeds.push_back(units / UnitsPerMetre / (time - Settle) * MphPerMps);
        time = units = 0;
    }

    std::string SpeedTest::Problem() const
    {
        return Walk() < 1 || Jog() < Walk() * 1.2 || Sprint() < Jog() * 1.05 || Sprint() > 30 ? "something was in the way" : "";
    }

    bool SpeedTest::Proportional() const
    {
        for (size_t i = 0; i < 6; i += 2)
            if (std::abs(speeds[i + 1] / speeds[i] / Slow - 1) >= 0.15) return false;
        return true;
    }

    std::string SpeedTest::Csv() const
    {
        std::string text = "gait,rate,mph\r\n";
        for (size_t i = 0; i < speeds.size(); i++) text += std::format("{},{},{:.2f}\r\n", Name(Steps[i].gait), Steps[i].rate, speeds[i]);
        return text;
    }
}

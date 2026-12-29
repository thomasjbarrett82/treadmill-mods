#include "Runner.h"

#include "Game.h"

namespace SkyRun
{
    static ModSettings Loaded()
    {
        ModSettings s;
        s.Load();
        return s;
    }

    Runner::Runner()
        : settings(Loaded()), bridge(settings.bridgePort),
          config(settings.bridgeFile.empty() ? Folder::File(BridgeConfig::FileName) : BridgeConfig::PathFor(Text::Wide(settings.bridgeFile))),
          // The host asks on its own thread, but only for what the menu changes before asking it to start.
          host(settings.bridgePort, [this] {
              return BridgeLaunch{ .program = Text::Wide(settings.bridgeFile), .config = config.FilePath(), .output = Folder::File(Folder::Bridge), .activities = Folder::File(Folder::Activities),
                  .port = settings.bridgePort, .simulate = settings.bridgeSimulate, .log = settings.bridgeLog };
          }, [this] { return bridge.Connected(); }),
          session([this](const std::string& m) { return bridge.Send(m); }, [this] { return bridge.Connection(); }),
          mover(settings), navigator(mover, settings, overlay),
          menu(settings, navigator, overlay, config, host, { [this](bool on) { SetActive(on); }, [this] { return active; }, [this] { session.Discard(); }, [this] { StartSpeedTest(); }, [this] { return BridgeStatus(); } })
    {
        overlay.Install();
        if (settings.bridgeAutoStart) host.Start();
        navigator.courses = Course::Load(settings.CourseFolders());
        navigator.courseFinished = [this](const std::string& name) { CourseFinished(name); };
        UseSpeeds();
        overlay.Notice(std::format("SkyRun loaded. {}: follow the treadmill. {}: menu.", Keys::Name(settings.toggleKey), Keys::Name(settings.menuKey)));
        if (!settings.problem.empty()) overlay.Notice(settings.problem);
    }

    // --- keys ----------------------------------------------------------------------------

    bool Runner::KeyDown(std::uint32_t key)
    {
        if (broken) return false;
        try
        {
            if (key == settings.stopKey) { SetActive(false); speedTest.reset(); mover.Halt(); } // whatever else is going on
            auto down = [&](std::uint32_t a, std::uint32_t b) { return held.contains(a) || held.contains(b); };
            bool used = menu.TakeKey(key, down(Keys::LeftShift, Keys::RightShift), down(Keys::Control, Keys::RightControl), down(Keys::Alt, Keys::RightAlt));
            held.insert(key);
            if (used) return true;
            if (key == settings.toggleKey) SetActive(!active);
            else if (key == settings.autopilotKey) navigator.SetAutopilot(!navigator.Autopilot());
            else if (key == settings.menuKey) menu.Toggle();
            else return false;
            return true;
        }
        catch (const std::exception& e)
        {
            Folder::Error(std::string("Menu error: ") + e.what());
            menu.Hide();
            overlay.Notice("Menu error. Details are in errors.log");
            return true;
        }
    }

    void Runner::KeyUp(std::uint32_t key)
    {
        held.erase(key);
        menu.ReleaseKey(key);
    }

    // --- every frame ---------------------------------------------------------------------

    void Runner::SetActive(bool on)
    {
        if (on == active) return;
        active = on;
        speedTest.reset();
        if (on)
        {
            if (!settings.speedsMeasured) overlay.Notice("Your character's speed is not exact yet. Choose \"Measure the speeds\" in the menu, under Options.");
            if (settings.bridgeAutoStart) host.Start(); // End may have stopped it
            metres = seconds = 0;
            session.Begin(settings.recordActivities, settings.gpsLat, settings.gpsLong);
        }
        else
        {
            mover.Halt();
            mover.Unprotected();
            session.End();
        }
    }

    void Runner::Loading()
    {
        if (broken) return;
        SetActive(false);
        speedTest.reset();
        mover.Halt();
        mover.Unprotected();
        navigator.SetAutopilot(false);
        navigator.Reset();
        menu.Hide();
        held.clear();
    }

    void Runner::Tick(double elapsed)
    {
        if (broken) return;
        try { Step(elapsed); }
        catch (const std::exception& e)
        {
            // Better no mod than one that runs into the same trouble in every frame.
            broken = true;
            Folder::Error(std::string("Stopped by an error: ") + e.what());
            mover.Halt();
            mover.Unprotected();
            navigator.Reset();
            session.End();
            menu.Hide();
            overlay.Notice("SkyRun has stopped because of an error. Details are in errors.log");
        }
    }

    void Runner::Step(double elapsed)
    {
        for (auto notice = bridge.TakeNotice(); notice || (notice = host.TakeNotice()); notice = bridge.TakeNotice()) overlay.Notice(*notice);
        session.Update(!settings.inclineControl ? InclineMode::Off : settings.inclineDryRun ? InclineMode::Practice : InclineMode::On, settings.inclineScale, settings.inclineMin, settings.inclineMax);
        if (!Game::Me()->Is3DLoaded() || !Game::Me()->GetParentCell()) return; // still loading

        menu.Process();
        bool following = active || speedTest; // also while the belt is stopped
        mover.Unnoticed(settings.peopleIgnoreMe && following);
        mover.Unhurt(settings.cannotBeHurt && following);
        bool canMove = Game::CanMove() && !mover.Arriving();
        navigator.Update(active && canMove);
        std::string hud;
        if (speedTest)
        {
            MeasureSpeeds(elapsed, canMove);
            if (speedTest) hud = std::format("Measuring the speeds: {} ({}). {} stops it.", speedTest->Progress(), Name(speedTest->CurrentGait()), Keys::Name(settings.stopKey));
        }
        else if (active)
        {
            auto data = bridge.Current();
            pace.Update(canMove && data ? data->speedMps * MphPerMps : 0);
            if (auto last = bridge.Latest(); last && last->sessionM && last->sessionS) metres = *last->sessionM, seconds = *last->sessionS;

            if (pace.Current() == Gait::Stopped) mover.Halt(); // normal controls work while the belt is stopped
            else navigator.Steer(pace, elapsed);

            if (session.WantsMove())
            {
                auto at = Game::Position();
                session.Move(at.x / UnitsPerMetre, at.y / UnitsPerMetre, at.z / UnitsPerMetre, pace.Current() != Gait::Stopped ? Game::SlopeAhead() : std::nullopt);
            }
            if (settings.showHud) hud = HudText(data, canMove);
        }
        navigator.Show();
        overlay.Hud(hud);
    }

    void Runner::CourseFinished(const std::string& name)
    {
        session.EndLap();
        overlay.Notice(std::format("{} finished! {} in {} so far.", name, UnitText::Distance(metres, settings.units), UnitText::Duration(seconds)));
    }

    // --- the speed test ------------------------------------------------------------------

    void Runner::UseSpeeds() { pace.walkMph = settings.walkMph, pace.jogMph = settings.jogMph, pace.sprintMph = settings.sprintMph; }

    void Runner::StartSpeedTest()
    {
        SetActive(false);
        speedTest.emplace();
    }

    void Runner::MeasureSpeeds(double elapsed, bool canMove)
    {
        if (!canMove)
        {
            speedTest.reset();
            mover.Halt();
            overlay.Notice("Speed test stopped.");
            return;
        }
        auto at = Game::Position();
        speedTest->Update(elapsed, at.x, at.y);
        if (!speedTest->Done())
        {
            pace.Hold(speedTest->CurrentGait(), speedTest->Rate());
            mover.Walk(pace);
            return;
        }
        auto test = *std::exchange(speedTest, std::nullopt);
        mover.Halt();
        Files::Write(Folder::File(Folder::Speeds), test.Csv());
        if (auto problem = test.Problem(); !problem.empty())
        {
            overlay.Notice(std::format("The speeds make no sense: {}. Try again elsewhere.", problem));
            return;
        }
        settings.walkMph = test.Walk(), settings.jogMph = test.Jog(), settings.sprintMph = test.Sprint(), settings.speedsMeasured = true;
        settings.Save();
        UseSpeeds();
        overlay.Notice(std::format("Measured: walk {:.1f}, jog {:.1f}, sprint {:.1f} mph.", test.Walk(), test.Jog(), test.Sprint()));
        if (!test.Proportional()) overlay.Notice("But the character does not slow down as much as it should, so other speeds will be off. See speeds.csv");
    }

    // --- display -------------------------------------------------------------------------

    std::string Runner::BridgeStatus() const
    {
        if (!bridge.Connected()) return host.Status();
        auto status = bridge.TreadmillStatus();
        if (status == "starting" || status == "connecting") return "Connecting to the treadmill";
        if (status == "reconnecting") return "Treadmill not found, trying again";
        if (status == "crashed") return "Bridge problem: restart it from the menu";
        if (status.starts_with("simulated")) return "Simulated treadmill";
        return bridge.Current() ? "Connected" : "No signal from treadmill";
    }

    std::string Runner::InclineStatus(const std::optional<Telemetry>& data) const
    {
        if (!settings.inclineControl || !data) return "";
        if (settings.inclineDryRun) return std::format("incline {:.1f}% (practice)", data->practicePct.value_or(0));
        return data->canIncline ? std::format("incline {:.1f}%", data->inclinePct.value_or(0)) : "incline control is off in the bridge";
    }

    std::string Runner::HudText(const std::optional<Telemetry>& data, bool canMove) const
    {
        std::string status = !data ? BridgeStatus() : !canMove ? "Waiting until you can walk" : pace.Current() == Gait::Stopped ? "Belt stopped" : std::string(Name(pace.Current()));
        if (data && bridge.TreadmillStatus().starts_with("simulated")) status += " (simulated)";
        if (data && pace.Current() > Gait::Walk && Game::Me()->IsOverEncumbered()) status += ", but you carry too much to run";
        double mps = data ? data->speedMps : 0;
        return std::format("{}   {}\n{}   {}\n{}   slope {:.0f}%   {}\n{}", UnitText::Speed(mps, settings.units), UnitText::Pace(mps, settings.units), UnitText::Distance(metres, settings.units),
            UnitText::Duration(seconds), status, data ? data->slopePct : 0, InclineStatus(data), navigator.Status());
    }
}

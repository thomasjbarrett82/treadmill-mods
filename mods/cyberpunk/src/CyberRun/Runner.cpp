#include "Runner.h"

namespace CyberRun
{
    static ModSettings Loaded()
    {
        ModSettings s;
        s.Load();
        return s;
    }

    Runner::Runner(Input& in, const std::filesystem::path& game)
        : input(in), settings(Loaded()), bridge(settings.bridgePort),
          config(settings.bridgeFile.empty() ? Folder::File(BridgeConfig::FileName) : BridgeConfig::PathFor(Text::Wide(settings.bridgeFile))),
          // The host asks on its own thread, but only for what the menu changes before asking it to start.
          host(settings.bridgePort, [this] {
              return BridgeLaunch{ .program = Text::Wide(settings.bridgeFile), .config = config.FilePath(), .output = Folder::File(Folder::Bridge), .activities = Folder::File(Folder::Activities),
                  .port = settings.bridgePort, .simulate = settings.bridgeSimulate, .log = settings.bridgeLog };
          }, [this] { return bridge.Connected(); }),
          session([this](const std::string& m) { return bridge.Send(m); }, [this] { return bridge.Connection(); }),
          mover(input, settings), navigator(mover, settings, game, [this](std::string text) { Notice(std::move(text)); }),
          menu(settings, navigator, input, [this](std::string text) { Notice(std::move(text)); }, config, host,
              { [this](bool on) { SetActive(on); }, [this] { return active; }, [this] { session.Discard(); }, [this] { return BridgeStatus(); } })
    {
        if (settings.bridgeAutoStart) host.Start();
        navigator.courses = Course::Load(settings.CourseFolders());
        navigator.courseFinished = [this](const std::string& name) { CourseFinished(name); };
        Notice(std::format("CyberRun loaded. {}: follow the treadmill. {}: menu.", Keys::Name(settings.toggleKey), Keys::Name(settings.menuKey)));
        if (!settings.problem.empty()) Notice(settings.problem);
    }

    // --- keys ----------------------------------------------------------------------------

    /// The game sees the keys too. Those that the mod uses mean nothing to it, unless the player has changed that.
    void Runner::TakeKeys(const GameState& state)
    {
        bool here = input.Focused(), play = here && state.loaded && !state.paused && !state.overlay;
        for (auto key : Keys::All())
        {
            bool down = here && input.Down(key);
            if (down == held.contains(key)) continue;
            if (!down)
            {
                held.erase(key);
                menu.ReleaseKey(key);
                continue;
            }
            held.insert(key);
            if (key == settings.stopKey) SetActive(false); // whatever else is going on
            // While walking, the game's own keys are pressed by the mod.
            if (play && !(active && (key == settings.forwardKey || key == settings.sprintKey))) Press(key);
        }
    }

    void Runner::Press(std::uint32_t key)
    {
        if (menu.TakeKey(key)) return;
        if (key == settings.toggleKey) SetActive(!active);
        else if (key == settings.autopilotKey) navigator.SetAutopilot(!navigator.Autopilot());
        else if (key == settings.menuKey) menu.Toggle();
    }

    // --- every frame ---------------------------------------------------------------------

    void Runner::SetActive(bool on)
    {
        if (on == active) return;
        active = on;
        if (on)
        {
            if (settings.bridgeAutoStart) host.Start(); // End may have stopped it
            metres = seconds = 0;
            session.Begin(settings.recordActivities, settings.gpsLat, settings.gpsLong);
        }
        else session.End();
    }

    void Runner::Loading()
    {
        SetActive(false);
        navigator.SetAutopilot(false);
        navigator.Reset();
        mover.ForgetJump();
        menu.Hide();
    }

    std::string Runner::Tick(std::string_view text)
    {
        Orders orders;
        if (!broken)
            try { Step(GameState::Parse(text), orders); }
            catch (const std::exception& e)
            {
                // Better no mod than one that runs into the same trouble in every frame.
                broken = true;
                Folder::Error(std::string("Stopped by an error: ") + e.what());
                session.End();
                orders = {};
                Notice("CyberRun has stopped because of an error. Details are in errors.log");
            }
        if (broken) input.Hold(0, 0);
        orders.notices = std::exchange(notices, {});
        return orders.Json();
    }

    void Runner::Step(const GameState& state, Orders& orders)
    {
        for (auto notice = bridge.TakeNotice(); notice || (notice = host.TakeNotice()); notice = bridge.TakeNotice()) Notice(*notice);
        session.Update(!settings.inclineControl ? InclineMode::Off : settings.inclineDryRun ? InclineMode::Practice : InclineMode::On, settings.inclineScale, settings.inclineMin, settings.inclineMax);
        if (loaded && !state.loaded) Loading();
        loaded = state.loaded;
        TakeKeys(state);
        if (!state.loaded || state.paused)
        {
            navigator.LookAhead(); // the script turns the camera back
            input.Hold(0, 0); // the belt runs on, but the game stands still
            return;
        }

        mover.Begin(state);
        menu.Process(state, orders);
        orders.unseen = settings.peopleIgnoreMe && active; // also while the belt is stopped
        orders.unhurt = settings.cannotBeHurt && active;
        bool canMove = state.canMove && !state.overlay && input.Focused() && !mover.Arriving();
        navigator.Update(active && canMove);
        if (active)
        {
            auto data = bridge.Current();
            pace.Update(canMove && data ? data->speedMps * MphPerMps : 0, settings.lively);
            if (auto last = bridge.Latest(); last && last->sessionM && last->sessionS) metres = *last->sessionM, seconds = *last->sessionS;
            if (pace.Current() != Gait::Stopped) navigator.Steer(pace, orders); // normal controls work while the belt is stopped
            if (session.WantsMove()) session.Move(state.at.x, state.at.y, state.at.z, pace.Current() != Gait::Stopped ? state.Slope() : std::nullopt);
            orders.wantGround = pace.Current() != Gait::Stopped;
            if (settings.showHud) orders.hud = HudText(data, canMove);
        }
        navigator.Look(orders);
        mover.Finish(orders);
        navigator.Show(orders);
        menu.Show(orders);
    }

    void Runner::CourseFinished(const std::string& name)
    {
        session.EndLap();
        Notice(std::format("{} finished! {} in {} so far.", name, UnitText::Distance(metres, settings.units), UnitText::Duration(seconds)));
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
        double mps = data ? data->speedMps : 0;
        return std::format("{}   {}\n{}   {}\n{}   slope {:.0f}%   {}\n{}", UnitText::Speed(mps, settings.units), UnitText::Pace(mps, settings.units), UnitText::Distance(metres, settings.units),
            UnitText::Duration(seconds), status, data ? data->slopePct : 0, InclineStatus(data), navigator.Status());
    }
}

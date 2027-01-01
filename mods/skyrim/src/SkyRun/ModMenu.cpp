#include "ModMenu.h"

#include "Game.h"

namespace SkyRun
{
    static constexpr double RepeatAfter = 0.4, RepeatEvery = 0.09;



    ModMenu::ModMenu(ModSettings& s, Navigator& n, Overlay& o, BridgeConfig& c, BridgeHost& h, Actions a)
        : settings(s), navigator(n), overlay(o), config(c), host(h), actions(std::move(a))
    {
        main.items.push_back(MenuItem::Switch("Follow the treadmill", "Your character moves when the belt does.", actions.isActive, actions.setActive));
        main.items.push_back(MenuItem::Switch("Autopilot", "Steers to your course or map marker, or along the road if you have neither. Otherwise you steer with the camera.",
            [this] { return navigator.Autopilot(); }, [this](bool on) { navigator.SetAutopilot(on); }));
        main.items.push_back(MenuItem::Choice<WalkOn>("Autopilot walks on", "Roads: also paths, even if that is longer. Direct: the shortest way that can be walked.",
            [this] { return settings.walkOn; }, [this](WalkOn v) { settings.walkOn = v; settings.Save(); }, [](const WalkOn& v) { return std::string(v == WalkOn::Roads ? "Roads" : "Direct"); },
            { WalkOn::Roads, WalkOn::Direct }));
        Option(main, "Show the path", "Dots on the ground show where the autopilot is going.", settings.showPath);
        SubMenu(main, "Places", "Jump to a place.", places);
        FillPlaces();
        SubMenu(main, "Courses", "", courses);
        courses.opening = [this] {
            navigator.courses = Course::Load(settings.CourseFolders()); // the course builder may have saved some
            FillCourses();
        };
        Button(main, "Wander", "Autopilot to one random place after another, outside the cities.", [this] { navigator.Wander(); });
        Button(main, "Stop course or wandering", "", [this] { navigator.StopCourse(); navigator.StopWandering(); });
        SubMenu(main, "World", "Weather and time of day.", world);
        world.items.push_back(MenuItem::Choice<std::string>("Weather", "It stays until you choose another, or give it back to the game. Give it back before you save.", [] { return Sky::Weather(); },
            [](std::string v) { Sky::SetWeather(v); }, [](const std::string& v) { return v; }, Sky::Weathers()));
        std::vector<int> hours;
        for (int hour = 0; hour < 24; hour++) hours.push_back(hour);
        world.items.push_back(MenuItem::Choice<int>("Time of day", "The clock runs on from there.", [] { return Sky::Hour(); }, [](int v) { Sky::SetHour(v); },
            [](const int& v) { return std::format("{} {}", (v + 11) % 12 + 1, v < 12 ? "AM" : "PM"); }, hours));
        SubMenu(main, "Camera", "Look around on autopilot.", camera);
        SubMenu(main, "Incline", "Control the treadmill's incline.", incline);
        SubMenu(main, "Bridge", "Connection to the treadmill.", bridgeMenu);
        SubMenu(main, "Options", "", options);
        SubMenu(options, "Keys", "", keys);
        SubMenu(options, "Advanced", "", advanced);
        Button(main, "Discard this activity", "Deletes the recording of this session. It is otherwise saved when you stop following.", actions.discard);

        Option(incline, "Control the treadmill's incline", "MOVES THE REAL TREADMILL to match the ground. Must also be allowed in the Bridge menu.", settings.inclineControl);
        Option(incline, "Practice mode", "Shows incline changes without sending them.", settings.inclineDryRun);
        Number(incline, "Lowest incline (%)", "The treadmill never goes below this while incline control is on.", settings.inclineMin, { 0, 0.5, 1, 1.5, 2, 3 },
            [this] { settings.inclineMax = std::max(settings.inclineMin, settings.inclineMax); });
        Number(incline, "Steepest incline (%)", "", settings.inclineMax, { 1, 2, 3, 4, 5, 6, 8, 10, 12, 15 }, [this] { settings.inclineMin = std::min(settings.inclineMin, settings.inclineMax); });
        Number(incline, "Hill strength", "1 matches the slope in the game. 0.5 halves it.", settings.inclineScale, { 0.25, 0.5, 0.75, 1, 1.25, 1.5 });

        options.items.push_back(MenuItem::Choice<Units>("Units", "", [this] { return settings.units; }, [this](Units v) { settings.units = v; settings.Save(); },
            [](const Units& v) { return std::string(v == Units::Imperial ? "Imperial" : "Metric"); }, { Units::Imperial, Units::Metric }));
        Option(options, "Show speed and distance", "", settings.showHud);
        Option(options, "Record activities", "Saves a FIT and a TCX file of each session of a minute or more. Applies from the next session.", settings.recordActivities);
        Option(options, "Enemies and animals ignore me", "Nobody notices or fights you while you follow the treadmill, even when the belt is stopped. Turn it off if you want to fight.", settings.peopleIgnoreMe);
        Option(options, "Can't be hurt", "The game's own god mode while you follow the treadmill, even when the belt is stopped: no harm from fights, traps or falls.", settings.cannotBeHurt);
        Option(options, "Never get tired", "Your stamina stays full while the treadmill is moving you. Without it the character cannot sprint for long.", settings.neverTired);
        Button(options, "Measure the speeds", "Do this once. Stand with 200 m of level, empty ground ahead of you, such as the plain around Whiterun, with your weapon away. Your character walks and runs for half a minute.",
            [this] { Hide(); actions.measure(); });
        Key(keys, "Follow the treadmill", settings.toggleKey);
        Key(keys, "Autopilot", settings.autopilotKey);
        Key(keys, "Menu", settings.menuKey);
        Key(keys, "Stop", settings.stopKey);
        keys.opening = [this] { notes.clear(); takeKey = nullptr; };
        FillBridge();
        FillAdvanced();

        Option(camera, "Look around on autopilot", "Now and then the camera slowly glances left, right or up. Move the camera yourself to take over. Third person only.", settings.lookAround);
        Option(camera, "Look at sights", "Often picks a famous building or landmark nearby, instead of any direction.", settings.lookAtSights);
        Number(camera, "Glance every (seconds)", "", settings.lookEvery, { 10, 15, 20, 30, 40, 60 });
        Number(camera, "Look for (seconds)", "", settings.lookHold, { 1, 2, 3, 5, 8, 10 });
        Number(camera, "Angle to the sides", "In degrees.", settings.lookSideAngle, { 0, 15, 30, 45, 60, 90 });
        Number(camera, "Angle up", "In degrees.", settings.lookUpAngle, { 0, 10, 15, 20, 30 });
    }

    // --- keys ----------------------------------------------------------------------------

    /// The number pad, as in the GTA mods, or the arrow keys.
    static std::optional<MenuKey> Navigation(std::uint32_t key)
    {
        switch (key)
        {
        case Keys::Num8: case Keys::Up: return MenuKey::Up;
        case Keys::Num2: case Keys::Down: return MenuKey::Down;
        case Keys::Num4: case Keys::Left: return MenuKey::Left;
        case Keys::Num6: case Keys::Right: return MenuKey::Right;
        case Keys::Num5: case Keys::Enter: case Keys::NumEnter: return MenuKey::Choose;
        case Keys::Num0: case Keys::Insert: case Keys::Backspace: return MenuKey::Back;
        default: return std::nullopt;
        }
    }

    bool ModMenu::TakeKey(std::uint32_t key, bool shift, bool control, bool alt)
    {
        if (auto entry = stack.Entry())
        {
            if (key == Keys::Enter || key == Keys::NumEnter) stack.EndEntry(true);
            else if (key == Keys::Delete || key == Keys::Escape) stack.EndEntry(false);
            else if (key == Keys::Backspace) entry->Erase();
            else if (key == Keys::V && control && !alt) entry->Add(Keys::Clipboard());
            else entry->Add(Keys::Typed(key, shift, control, alt));
            return true;
        }
        if (!stack.Current()) return false;
        if (auto move = Navigation(key))
        {
            takeKey = nullptr;
            stack.Press(*move);
            repeating = *move == MenuKey::Choose || *move == MenuKey::Back ? 0 : key;
            repeated = false;
            sinceRepeat.Restart();
            return true;
        }
        if (!takeKey || key == Keys::Escape || key == Keys::Control || key == Keys::RightControl || key == Keys::LeftShift || key == Keys::RightShift || key == Keys::Alt || key == Keys::RightAlt) return false;
        std::exchange(takeKey, nullptr)(key);
        return true;
    }

    void ModMenu::Repeat()
    {
        auto move = Navigation(repeating);
        if (!move || stack.Entry() || sinceRepeat.Seconds() < (repeated ? RepeatEvery : RepeatAfter)) return;
        repeated = true;
        sinceRepeat.Restart();
        stack.Press(*move);
    }

    void ModMenu::Key(MenuPage& menu, const std::string& title, std::uint32_t& mine)
    {
        MenuItem item(title, "Choose it, then press the new key. Press the old one to keep it.");
        item.value = [this, title, &mine] { auto note = notes.find(title); return note == notes.end() ? Keys::Name(mine) : note->second; };
        item.chosen = [this, title, &mine] {
            notes[title] = "Press a key...";
            takeKey = [this, title, &mine](std::uint32_t key) {
                bool taken = false;
                for (auto used : { &settings.toggleKey, &settings.autopilotKey, &settings.menuKey, &settings.stopKey }) taken |= used != &mine && *used == key;
                // The bridge listens for its own stop key, so only Stop may share it.
                taken |= &mine != &settings.stopKey && Text::Same(Keys::Name(key), bridge.stopKey);
                if (taken) { notes[title] = std::format("{} ({} is in use)", Keys::Name(mine), Keys::Name(key)); return; }
                notes.erase(title);
                mine = key;
                settings.Save();
            };
        };
        menu.items.push_back(std::move(item));
    }

    // --- kinds of items ------------------------------------------------------------------

    void ModMenu::SubMenu(MenuPage& menu, std::string title, std::string description, MenuPage& to)
    {
        MenuItem item(std::move(title), std::move(description));
        item.value = [] { return ">"; };
        item.chosen = [this, &to] { stack.Open(to); };
        menu.items.push_back(std::move(item));
    }

    void ModMenu::Button(MenuPage& menu, std::string title, std::string description, std::function<void()> action)
    {
        menu.items.emplace_back(std::move(title), std::move(description)).chosen = std::move(action);
    }

    void ModMenu::Option(MenuPage& menu, std::string title, std::string description, bool& value, std::function<void()> then)
    {
        menu.items.push_back(MenuItem::Switch(std::move(title), std::move(description), [&value] { return value; }, [this, &value, then](bool on) {
            value = on;
            if (then) then();
            settings.Save();
        }));
    }

    static std::string ShowNumber(const double& v) { return Text::Show(v); }

    void ModMenu::Number(MenuPage& menu, std::string title, std::string description, double& value, std::vector<double> choices, std::function<void()> then)
    {
        menu.items.push_back(MenuItem::Choice<double>(std::move(title), std::move(description), [&value] { return value; }, [this, &value, then](double v) {
            value = v;
            if (then) then();
            settings.Save();
        }, ShowNumber, std::move(choices)));
    }

    void ModMenu::Typed(MenuPage& menu, std::string title, std::string description, std::function<std::string()> get, std::function<bool(const std::string&)> set, bool secret)
    {
        MenuItem item(title, std::move(description));
        item.value = [this, title, get] { auto note = notes.find(title); return note == notes.end() ? Short(get()) : note->second; };
        item.chosen = [this, title, get, set, secret] {
            notes.erase(title);
            stack.Ask({ title, secret ? "" : get(), secret, [this, title, set](std::string typed) {
                if (typed.empty()) return;
                if (set(typed)) settings.Save();
                else notes[title] = "Not valid";
            } });
        };
        menu.items.push_back(std::move(item));
    }

    // --- pages ---------------------------------------------------------------------------

    void ModMenu::FillAdvanced()
    {
        auto setFolders = [this](const std::string& folders) {
            settings.courseFolders = folders;
            navigator.courses = Course::Load(settings.CourseFolders());
            return true;
        };
        auto degrees = [](double& value, double limit) {
            return [&value, limit](const std::string& typed) {
                auto v = Text::Number(typed);
                if (!v || !(std::abs(*v) <= limit)) return false;
                value = *v;
                return true;
            };
        };
        Typed(advanced, "More course folders", "Separate several with semicolons.", [this] { return settings.courseFolders; }, setFolders);
        Button(advanced, "Forget the extra course folders", "The courses that come with the mod stay.", [this, setFolders] { setFolders(""); settings.Save(); });
        Typed(advanced, "Map latitude", "Where on Earth the middle of the game map goes in activity files. Applies from the next session.",
            [this] { return Text::Show(settings.gpsLat, 5); }, degrees(settings.gpsLat, 80));
        Typed(advanced, "Map longitude", "Where on Earth the middle of the game map goes in activity files. Applies from the next session.",
            [this] { return Text::Show(settings.gpsLong, 5); }, degrees(settings.gpsLong, 179));
    }

    void ModMenu::FillPlaces()
    {
        for (auto& place : Place::All())
        {
            auto& item = places.items.emplace_back(std::string(place.name), "Takes you there. A course you are on ends, and can be resumed.");
            item.value = [&place] { return std::string(place.area); };
            item.chosen = [this, &place] { next = [this, &place] { navigator.JumpTo(place); }; };
        }
    }

    void ModMenu::FillCourses()
    {
        courses.items.clear();
        courses.items.push_back(MenuItem::Switch("Show all courses", "Include those not marked as suitable for running.", [this] { return settings.showAllCourses; }, [this](bool on) {
            settings.showAllCourses = on;
            settings.Save();
            FillCourses();
        }));
        for (auto& course : navigator.courses)
        {
            if (!course.forRunning && !settings.showAllCourses) continue;
            int saved = navigator.SavedProgress(course), count = int(course.points.size());
            if (saved > 0 && saved < count) AddCourse(course, saved, std::format("Resume at {}/{}", saved + 1, count));
            AddCourse(course, 0, saved > 0 ? "Start again" : std::format("{} waypoints", count));
        }
        if (courses.items.size() == 1) courses.items.emplace_back("No courses found", "Install the mod again to get them.");
    }

    void ModMenu::AddCourse(const Course& course, int index, std::string note)
    {
        auto& item = courses.items.emplace_back(course.name, course.description);
        item.value = [note = std::move(note)] { return note; };
        item.chosen = [this, course, index] { next = [this, course, index] { navigator.StartCourse(course, index); }; };
    }

    // --- every tick ----------------------------------------------------------------------

    void ModMenu::Hide()
    {
        stack.Close();
        takeKey = nullptr;
        repeating = 0;
        SetControl();
        overlay.Menu(stack);
    }

    void ModMenu::Toggle()
    {
        if (stack.Current()) Hide();
        else
        {
            ReadBridge();
            stack.Open(main);
        }
    }

    void ModMenu::Process()
    {
        Repeat();
        if (next)
        {
            auto action = std::exchange(next, nullptr);
            Hide();
            action();
        }
        UpdateBridge();
        SetControl();
        overlay.Menu(stack);
    }

    /// Tells other mods that the user is typing, so that their keys do nothing either.
    void ModMenu::SetControl()
    {
        if (Typing() == textInput) return;
        textInput = Typing();
        if (auto controls = RE::ControlMap::GetSingleton()) controls->AllowTextInput(textInput);
    }
}

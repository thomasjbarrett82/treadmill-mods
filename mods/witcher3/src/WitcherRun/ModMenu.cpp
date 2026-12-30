#include "ModMenu.h"

namespace WitcherRun
{
    static constexpr double RepeatAfter = 0.4, RepeatEvery = 0.09;
    static constexpr int Rows = 14;

    struct Weather { const char* state; const char* name; };
    /// Those that nearly every land has. The game changes the weather again after a while.
    static constexpr Weather Weathers[] = { { "", "The game's own" }, { "WT_Clear", "Clear" }, { "WT_Light_Clouds", "Light clouds" }, { "WT_Mid_Clouds", "Clouds" }, { "WT_Heavy_Clouds", "Heavy clouds" },
        { "WT_Rain_Storm", "Storm" }, { "WT_Snow", "Snow" } };

    ModMenu::ModMenu(ModSettings& s, Navigator& n, const Input& i, std::function<void(std::string)> say, BridgeConfig& c, BridgeHost& h, Actions a)
        : settings(s), navigator(n), input(i), notice(std::move(say)), config(c), host(h), actions(std::move(a))
    {
        main.items.push_back(MenuItem::Switch("Follow the treadmill", "Your character moves when the belt does.", actions.isActive, actions.setActive));
        main.items.push_back(MenuItem::Switch("Autopilot", "Steers to your course or map marker, or along the road if you have neither. Otherwise you steer with the mouse.",
            [this] { return navigator.Autopilot(); }, [this](bool on) { navigator.SetAutopilot(on); }));
        main.items.push_back(MenuItem::Choice<WalkOn>("Autopilot walks on", "Roads: also paths, even if that is longer. Direct: the shortest way, also through fields and woods.",
            [this] { return settings.walkOn; }, [this](WalkOn v) { settings.walkOn = v; settings.Save(); }, [](const WalkOn& v) { return std::string(v == WalkOn::Roads ? "Roads" : "Direct"); },
            { WalkOn::Roads, WalkOn::Direct }));
        Option(main, "Show the path", "Dots on the ground show where the autopilot is going.", settings.showPath);
        SubMenu(main, "Places", "Jump to a place in this land.", places);
        places.opening = [this] { FillPlaces(); };
        SubMenu(main, "Courses", "", courses);
        courses.opening = [this] {
            // The course builder may have saved one meanwhile.
            navigator.courses = Course::Load(settings.CourseFolders());
            FillCourses();
        };
        Button(main, "Wander", "Autopilot to one random place after another.", [this] { navigator.Wander(); });
        Button(main, "Stop course or wandering", "", [this] { navigator.StopCourse(); navigator.StopWandering(); });
        SubMenu(main, "World", "Weather and time of day.", world);
        std::vector<std::string> weathers;
        for (auto& w : Weathers) weathers.push_back(w.state);
        world.items.push_back(MenuItem::Choice<std::string>("Weather", "Not every land has every kind. The game changes it again after a while.", [this] { return weather; },
            [this](std::string v) { newWeather = weather = v; }, [](const std::string& v) {
                for (auto& w : Weathers) if (v == w.state) return std::string(w.name);
                return v;
            }, weathers));
        std::vector<int> hours;
        while (hours.size() < 24) hours.push_back(int(hours.size()));
        world.items.push_back(MenuItem::Choice<int>("Time of day", "The clock runs on from there.", [this] { return hour; }, [this](int v) { newHour = hour = v; },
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
        options.items.push_back(MenuItem::Choice<bool>("Running speeds", "Lively: jogging and sprinting are faster in the game than on the belt. True: the same. Walking always matches, and the figures on screen are always the treadmill's.",
            [this] { return settings.lively; }, [this](bool v) { settings.lively = v; settings.Save(); }, [](const bool& v) { return std::string(v ? "Lively" : "True"); }, { true, false }));
        Option(options, "Show speed and distance", "", settings.showHud);
        Option(options, "Record activities", "Saves a FIT and a TCX file of each session of a minute or more. Applies from the next session.", settings.recordActivities);
        Option(options, "Enemies ignore me", "People, beasts and monsters leave you alone while you follow the treadmill, even when the belt is stopped. Turn it off if you want to fight.", settings.peopleIgnoreMe);
        Option(options, "Can't be hurt", "While you follow the treadmill, even when the belt is stopped: no harm from fights or falls.", settings.cannotBeHurt);
        Option(options, "Never get tired", "Your stamina stays full while the treadmill is moving you.", settings.neverTired);
        Key(keys, "Follow the treadmill", settings.toggleKey);
        Key(keys, "Autopilot", settings.autopilotKey);
        Key(keys, "Menu", settings.menuKey);
        Key(keys, "Stop", settings.stopKey);
        keys.opening = [this] { notes.clear(); takeKey = nullptr; };
        FillBridge();
        FillAdvanced();

        Option(camera, "Camera follows the way", "The autopilot turns the camera to where Geralt goes. When you move the mouse, the camera is yours for a few seconds.", settings.cameraFollows);
        Option(camera, "Look around on autopilot", "Now and then the camera slowly turns left, right or up, and Geralt walks straight on. Move the mouse to look yourself.", settings.lookAround);
        Option(camera, "Look at sights", "Often picks a signposted place nearby, instead of any direction.", settings.lookAtSights);
        Number(camera, "Glance every (seconds)", "", settings.lookEvery, { 10, 15, 20, 30, 40, 60 });
        Number(camera, "Look for (seconds)", "", settings.lookHold, { 1, 2, 3, 5, 8, 10 });
        Number(camera, "Angle to the sides", "In degrees.", settings.lookSideAngle, { 0, 15, 30, 45, 60, 70 });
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
        case Keys::Num5: case Keys::Enter: return MenuKey::Choose;
        case Keys::Num0: case Keys::Insert: case Keys::Backspace: return MenuKey::Back;
        default: return std::nullopt;
        }
    }

    bool ModMenu::TakeKey(std::uint32_t key)
    {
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
        if (!takeKey || key == Keys::Escape) return false;
        std::exchange(takeKey, nullptr)(key);
        return true;
    }

    void ModMenu::Repeat()
    {
        auto move = Navigation(repeating);
        if (!move || sinceRepeat.Seconds() < (repeated ? RepeatEvery : RepeatAfter)) return;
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

    void ModMenu::Pasted(MenuPage& menu, std::string title, std::string description, std::function<std::string()> get, std::function<bool(const std::string&)> set)
    {
        MenuItem item(title, std::move(description) + " Copy it, then choose this to paste it.");
        item.value = [this, title, get] { auto note = notes.find(title); return note == notes.end() ? Short(get()) : note->second; };
        item.chosen = [this, title, set] {
            notes.erase(title);
            auto text = input.Clipboard();
            if (!text.empty() && set(text)) settings.Save();
            else notes[title] = text.empty() ? "Nothing copied" : "Not valid";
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
            return [&value, limit](const std::string& pasted) {
                auto v = Text::Number(pasted);
                if (!v || !(std::abs(*v) <= limit)) return false;
                value = *v;
                return true;
            };
        };
        Pasted(advanced, "More course folders", "Separate several with semicolons.", [this] { return settings.courseFolders; }, setFolders);
        Button(advanced, "Forget the extra course folders", "The courses that come with the mod stay.", [this, setFolders] { setFolders(""); settings.Save(); });
        Pasted(advanced, "Map latitude", "Where on Earth the middle of the game map goes in activity files. Applies from the next session.",
            [this] { return Text::Show(settings.gpsLat, 5); }, degrees(settings.gpsLat, 80));
        Pasted(advanced, "Map longitude", "Where on Earth the middle of the game map goes in activity files. Applies from the next session.",
            [this] { return Text::Show(settings.gpsLong, 5); }, degrees(settings.gpsLong, 179));
    }

    void ModMenu::FillPlaces()
    {
        places.items.clear();
        for (auto& place : navigator.Places())
        {
            auto& item = places.items.emplace_back(place.name, "Takes you there. A course you are on ends, and can be resumed.");
            item.chosen = [this, place] { next = [this, place] { navigator.JumpTo(place); }; };
        }
        if (places.items.empty()) places.items.emplace_back("None in this land", "");
    }

    void ModMenu::FillCourses()
    {
        courses.items.clear();
        courses.items.push_back(MenuItem::Switch("Show all courses", "Include those not marked as suitable for running.", [this] { return settings.showAllCourses; }, [this](bool on) {
            settings.showAllCourses = on;
            settings.Save();
            FillCourses();
        }));
        auto& tours = navigator.Tours();
        waiting = !tours;
        if (waiting) courses.items.emplace_back("Looking for good ways...", "Reads the map of this land. That takes up to half a minute.");
        auto all = navigator.courses;
        if (tours) all.insert(all.begin(), tours->begin(), tours->end());
        int elsewhere = 0;
        for (auto& course : all)
        {
            if (!course.forRunning && !settings.showAllCourses) continue;
            if (course.world != navigator.World()) { elsewhere++; continue; }
            int saved = navigator.SavedProgress(course), count = int(course.points.size());
            if (saved > 0 && saved < count) AddCourse(course, saved, std::format("Resume at {}/{}", saved + 1, count));
            AddCourse(course, 0, saved > 0 ? "Start again" : std::format("{} waypoints", count));
        }
        if (elsewhere) courses.items.emplace_back(std::format("{} more in other lands", elsewhere), "Travel there first, with the game's own map.");
        else if (courses.items.size() == 1) courses.items.emplace_back("None in this land", "");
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

    void ModMenu::Process(const GameState& state, Orders& orders)
    {
        hour = state.hour;
        Repeat();
        if (next)
        {
            auto action = std::exchange(next, nullptr);
            Hide();
            action();
        }
        UpdateBridge();
        if (waiting && stack.Current() == &courses && navigator.Tours()) FillCourses();
        orders.weather = std::exchange(newWeather, std::nullopt);
        orders.hour = std::exchange(newHour, std::nullopt);
    }

    void ModMenu::Show(Orders& orders) const
    {
        auto page = stack.Current();
        if (!page) return;
        int count = int(page->items.size()), first = MenuStack::FirstLine(page->selected, count, Rows), end = std::min(count, first + Rows);
        auto& view = orders.menu.emplace();
        view.title = page->title;
        view.selected = page->selected - first, view.above = first, view.below = count - end;
        for (int i = first; i < end; i++) view.lines.push_back({ page->items[size_t(i)].title, page->items[size_t(i)].value() });
        if (count > 0) view.description = page->items[size_t(page->selected)].description();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTRunV.Core;
using Treadmill.Shared;
using LemonUI;
using LemonUI.Menus;

namespace GTRunV;

public sealed partial class ModMenu
{
    readonly ObjectPool pool = new();
    readonly ModSettings settings;
    readonly Navigator navigator;
    readonly Func<bool> isActive;
    readonly MapSaver mapSaver;
    Action<Keys>? takeKey; // waiting for a new key to be pressed
    readonly NativeMenu main = Menu("GTRunV", "Treadmill mod");
    readonly NativeMenu courses = Menu("Courses", "Courses");
    bool refillCourses;
    readonly NativeCheckboxItem follow = new("Follow the treadmill", "Your character moves when the belt does.");
    readonly NativeCheckboxItem autopilot = new("Autopilot", "Steers to your course or map waypoint, or along the road if you have neither. Otherwise you steer with the camera.");

    public ModMenu(ModSettings settings, Navigator navigator, Action<bool> setActive, Action discard, Func<bool> isActive, MapSaver mapSaver,
        BridgeConfig config, BridgeHost host, Func<string> bridgeStatus)
    {
        this.settings = settings;
        this.navigator = navigator;
        this.isActive = isActive;
        this.mapSaver = mapSaver;
        (this.config, this.host, this.bridgeStatus) = (config, host, bridgeStatus);
        var options = Menu("Options", "Options");
        var incline = Menu("Incline", "Incline control");
        var camera = Menu("Camera", "Look around on autopilot");
        var places = Menu("Places", "Jump to a place");
        var world = Menu("World", "Weather and time of day");
        var keys = Menu("Keys", "Choose one, then press the new key");
        var advanced = Menu("Advanced", "Advanced");
        foreach (var menu in new[] { main, courses, places, world, camera, bridgeMenu, options, incline, keys, advanced }) pool.Add(menu);

        main.Add(follow);
        follow.Activated += (_, _) => setActive(follow.Checked);
        main.Add(autopilot);
        autopilot.Activated += (_, _) => navigator.Autopilot = autopilot.Checked;
        var walkOn = new NativeListItem<WalkOn>("Autopilot walks on", "Sidewalks: uses the road where there is none. Direct: the shortest way over any ground.",
            WalkOn.Roads, WalkOn.Sidewalks, WalkOn.Direct) { SelectedItem = settings.WalkOn };
        walkOn.ItemChanged += (_, e) => { settings.WalkOn = e.Object; settings.Save(); };
        main.Add(walkOn);
        Option(main, "Use crosswalks", "On sidewalks, the autopilot crosses streets at crosswalks where there are any.", settings.UseCrosswalks, v => settings.UseCrosswalks = v);
        Option(main, "Path on the minimap", "Shows where the autopilot is going.", settings.ShowPath, v => settings.ShowPath = v);
        main.AddSubMenu(places);
        FillPlaces(places);
        main.AddSubMenu(courses);
        courses.Shown += (_, _) =>
        {
            navigator.Library = CourseLibrary.Load(settings.AllCourseFolders); // the course builder may have saved some
            refillCourses = true;
        };
        Button(main, "Wander", "Autopilot to one random place after another.", navigator.Wander);
        Button(main, "Stop course or wandering", "", () => { navigator.StopCourse(); navigator.StopWandering(); });
        main.AddSubMenu(world);
        FillWorld(world);
        main.AddSubMenu(camera);
        main.AddSubMenu(incline);
        main.AddSubMenu(bridgeMenu);
        main.AddSubMenu(options);
        options.AddSubMenu(keys);
        options.AddSubMenu(advanced);
        Button(main, "Discard this activity", "Deletes the recording of this session. It is otherwise saved when you stop following.", discard);

        Option(incline, "Control the treadmill's incline", "MOVES THE REAL TREADMILL to match the road. Must also be allowed in the Bridge menu.", settings.InclineControl, v => settings.InclineControl = v);
        Option(incline, "Practice mode", "Shows incline changes without sending them.", settings.InclineDryRun, v => settings.InclineDryRun = v);
        // Changing one limit can move the other, so show both again.
        Action refresh = () => { };
        void Limit(string title, string description, Func<double> get, Action<double> set, params double[] choices) =>
            refresh += NumberItem(incline, title, description, get, v => { set(v); settings.Save(); refresh(); }, choices);
        Limit("Lowest incline (%)", "The treadmill never goes below this while incline control is on.", () => settings.InclineMin, v => { settings.InclineMin = v; settings.InclineMax = Math.Max(v, settings.InclineMax); }, 0, 0.5, 1, 1.5, 2, 3);
        Limit("Steepest incline (%)", "", () => settings.InclineMax, v => { settings.InclineMax = v; settings.InclineMin = Math.Min(v, settings.InclineMin); }, 1, 2, 3, 4, 5, 6, 8, 10, 12, 15);
        Number(incline, "Hill strength", "1 matches the slope in the game. 0.5 halves it.", settings.InclineScale, v => settings.InclineScale = v, 0.25, 0.5, 0.75, 1, 1.25, 1.5);

        var units = new NativeListItem<Units>("Units", Units.Imperial, Units.Metric) { SelectedItem = settings.Units };
        units.ItemChanged += (_, e) => { settings.Units = e.Object; settings.Save(); };
        options.Add(units);
        Option(options, "Show speed and distance", "", settings.ShowHud, v => settings.ShowHud = v);
        Option(options, "Record activities", "Saves a FIT and a TCX file of each session of a minute or more. Applies from the next session.", settings.RecordActivities, v => settings.RecordActivities = v);
        Option(options, "People ignore me", "While the treadmill is moving you.", settings.PeopleIgnoreMe, v => settings.PeopleIgnoreMe = v);
        Option(options, "No wanted level", "While the treadmill is moving you.", settings.NoWantedLevel, v => settings.NoWantedLevel = v);
        Option(options, "Never fall over", "Cars and bumps will not knock you down while the treadmill is moving you.", settings.NoRagdoll, v => settings.NoRagdoll = v);
        FillKeys(keys);
        FillBridge();
        FillAdvanced(advanced);

        Option(camera, "Look around on autopilot", "Now and then the camera slowly glances left, right or up. Move the camera yourself to take over.", settings.LookAround, v => settings.LookAround = v);
        Option(camera, "Look at sights", "Often picks a famous building or landmark that is in view, instead of any direction.", settings.LookAtSights, v => settings.LookAtSights = v);
        Number(camera, "Glance every (seconds)", "", settings.LookEvery, v => settings.LookEvery = v, 10, 15, 20, 30, 40, 60);
        Number(camera, "Look for (seconds)", "", settings.LookHold, v => settings.LookHold = v, 1, 2, 3, 5, 8, 10);
        Number(camera, "Angle to the sides", "In degrees.", settings.LookSideAngle, v => settings.LookSideAngle = v, 0, 15, 30, 45, 60, 90);
        Number(camera, "Angle up", "In degrees.", settings.LookUpAngle, v => settings.LookUpAngle = v, 0, 10, 15, 20, 30);
    }

    void FillKeys(NativeMenu menu)
    {
        Key(menu, "Follow the treadmill", () => settings.ToggleKey, k => settings.ToggleKey = k);
        Key(menu, "Autopilot", () => settings.AutopilotKey, k => settings.AutopilotKey = k);
        Key(menu, "Menu", () => settings.MenuKey, k => settings.MenuKey = k);
        Key(menu, "Stop", () => settings.StopKey, k => settings.StopKey = k);
    }

    void Key(NativeMenu menu, string title, Func<Keys> get, Action<Keys> set)
    {
        var item = new NativeItem(title, "Press Enter, then the new key. Escape cancels.", get().ToString());
        item.Activated += (_, _) =>
        {
            item.AltTitle = "Press a key...";
            takeKey = key =>
            {
                bool taken = new[] { settings.ToggleKey, settings.AutopilotKey, settings.MenuKey, settings.StopKey }.Contains(key) && key != get();
                // The bridge listens for its own stop key, so only Stop may share it.
                taken |= title != "Stop" && string.Equals(key.ToString(), config.StopKey, StringComparison.OrdinalIgnoreCase);
                if (key != Keys.Escape && !taken)
                {
                    set(key);
                    settings.Save();
                    showStopKeys();
                }
                item.AltTitle = taken ? $"{get()} ({key} is in use)" : get().ToString();
            };
        };
        menu.Add(item);
    }

    /// Returns true if the menu was waiting for a key and has used this one.
    public bool TakeKey(Keys key)
    {
        if (takeKey == null || key is Keys.Enter or Keys.Up or Keys.Down or Keys.Left or Keys.Right) return false; // the menu's own keys
        var take = takeKey;
        takeKey = null;
        take(key);
        return true;
    }

    /// An option typed on the game's on-screen keyboard. set returns false to refuse the text.
    NativeItem Text(NativeMenu menu, string title, string description, Func<string> get, Func<string, bool> set, bool secret = false)
    {
        var item = new NativeItem(title, description, Short(get()));
        item.Activated += (_, _) =>
        {
            // The game waits while the user types, so the character could not react to the belt.
            if (isActive()) { item.AltTitle = "Stop following first"; return; }
            string typed = Game.GetUserInput(WindowTitle.EnterMessage60, secret ? "" : get(), 250);
            if (string.IsNullOrWhiteSpace(typed)) return; // cancelled: the game then gives an empty text
            bool good = set(typed.Trim());
            if (good) settings.Save();
            item.AltTitle = good ? Short(get()) : "Not valid";
        };
        menu.Add(item);
        return item;
    }

    static string Short(string text) => text.Length > 20 ? "..." + text.Substring(text.Length - 17) : text;

    void FillAdvanced(NativeMenu menu)
    {
        void SetFolders(string folders)
        {
            settings.CourseFolders = folders;
            navigator.Library = CourseLibrary.Load(settings.AllCourseFolders);
        }
        var more = Text(menu, "More course folders", "Separate several with semicolons.", () => settings.CourseFolders, t => Set(() => SetFolders(t)));
        Button(menu, "Forget the extra course folders", "The courses that come with the mod stay.", () =>
        {
            SetFolders("");
            settings.Save();
            more.AltTitle = "";
        });
        Button(menu, "Save the map for the course builder", "Only needed if a mod or a game update changed the roads. It takes a moment.", mapSaver.Start);
        Text(menu, "Map latitude", "Where on Earth the middle of the game map goes in activity files. Applies from the next session.",
            () => settings.GpsLat.ToString(CultureInfo.InvariantCulture), t => Parse(t, 80) is { } v && Set(() => settings.GpsLat = v));
        Text(menu, "Map longitude", "Where on Earth the middle of the game map goes in activity files. Applies from the next session.",
            () => settings.GpsLong.ToString(CultureInfo.InvariantCulture), t => Parse(t, 179) is { } v && Set(() => settings.GpsLong = v));
    }

    static bool Set(Action action)
    {
        action();
        return true;
    }

    static double? Parse(string text, double limit) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && Math.Abs(v) <= limit ? v : null;

    void FillPlaces(NativeMenu menu)
    {
        // Add() lays the whole menu out again, so use it only for the last item.
        var items = Place.All.Select(place =>
        {
            var item = new NativeItem(place.Name, "Takes you there. A course you are on ends, and can be resumed.", place.Area);
            item.Activated += (_, _) =>
            {
                pool.HideAll();
                navigator.JumpTo(place);
            };
            return item;
        }).ToList();
        menu.Items.AddRange(items.Take(items.Count - 1));
        menu.Add(items[items.Count - 1]);
    }

    static void FillWorld(NativeMenu menu)
    {
        bool showing = false;
        var weather = new NativeListItem<string>("Weather", "The game changes it again in its own time.", Sky.Weathers.Select(w => w.Title).ToArray());
        weather.ItemChanged += (_, _) => { if (!showing) Sky.SetWeather(weather.SelectedIndex); };
        menu.Add(weather);

        var hours = Enumerable.Range(0, 24).Select(h => $"{(h + 11) % 12 + 1} {(h < 12 ? "AM" : "PM")}").ToArray();
        var time = new NativeListItem<string>("Time of day", "The clock runs on from there.", hours);
        time.ItemChanged += (_, _) => { if (!showing) Sky.SetHour(time.SelectedIndex); };
        menu.Shown += (_, _) =>
        {
            showing = true; // only shows them, does not set them
            if (Sky.WeatherIndex is >= 0 and var now) weather.SelectedIndex = now;
            time.SelectedIndex = Sky.Hour;
            showing = false;
        };
        menu.Add(time);
    }

    static NativeMenu Menu(string title, string subtitle) => new(title, subtitle) { MouseBehavior = MenuMouseBehavior.Disabled };

    static void Button(NativeMenu menu, string title, string description, Action action)
    {
        var item = new NativeItem(title, description);
        item.Activated += (_, _) => action();
        menu.Add(item);
    }

    void Option(NativeMenu menu, string title, string description, bool value, Action<bool> set)
    {
        var item = new NativeCheckboxItem(title, description, value);
        item.CheckboxChanged += (_, _) => { set(item.Checked); settings.Save(); };
        menu.Add(item);
    }

    void Number(NativeMenu menu, string title, string description, double value, Action<double> set, params double[] choices)
    {
        if (!choices.Contains(value)) choices = choices.Concat(new[] { value }).OrderBy(v => v).ToArray(); // from the file
        var item = new NativeListItem<double>(title, description, choices) { SelectedItem = value };
        item.ItemChanged += (_, e) => { set(e.Object); settings.Save(); };
        menu.Add(item);
    }

    void FillCourses()
    {
        var items = new List<NativeItem>();
        var all = new NativeCheckboxItem("Show all courses", "Include those not marked as suitable for running.", settings.ShowAllCourses);
        all.CheckboxChanged += (_, _) => { settings.ShowAllCourses = all.Checked; settings.Save(); refillCourses = true; };
        items.Add(all);
        foreach (var course in navigator.Library.Courses.Where(c => c.ForRunning || settings.ShowAllCourses))
        {
            int saved = navigator.SavedProgress(course), count = course.WayPointList.Count;
            if (saved > 0 && saved < count) items.Add(CourseItem(course, saved, $"Resume at {saved + 1}/{count}"));
            items.Add(CourseItem(course, 0, saved > 0 ? "Start again" : $"{count} waypoints"));
        }
        if (items.Count == 1) items.Add(new NativeItem("No courses found", "Install the mod again to get them.") { Enabled = false });

        // Add() lays the whole menu out again, so use it only for the last item.
        courses.Clear();
        courses.Items.AddRange(items.Take(items.Count - 1));
        courses.Add(items[items.Count - 1]);
    }

    NativeItem CourseItem(Course course, int index, string note)
    {
        var item = new NativeItem(course.Name, course.Description, note);
        item.Activated += (_, _) =>
        {
            pool.HideAll();
            navigator.StartCourse(course, index);
        };
        return item;
    }

    public void Hide() => pool.HideAll();

    public void Toggle()
    {
        if (pool.AreAnyVisible) pool.HideAll();
        else main.Visible = true;
    }

    public void Process(bool active)
    {
        follow.Checked = active; // these can also change by key
        autopilot.Checked = navigator.Autopilot;
        if (refillCourses)
        {
            // Not from the menu's own events: it is still using the old items then.
            refillCourses = false;
            FillCourses();
        }
        UpdateBridge();
        pool.Process();
    }
}

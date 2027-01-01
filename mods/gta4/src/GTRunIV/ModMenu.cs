using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTRunIV.Core;
using Treadmill.Shared;
using MenuItem = GTRunIV.Core.MenuItem;

namespace GTRunIV;

public sealed partial class ModMenu
{
    const int RepeatAfterMs = 400, RepeatMs = 90;

    readonly MenuStack stack = new();
    readonly Screen screen;
    readonly ModSettings settings;
    readonly Navigator navigator;
    readonly Func<bool> isActive;
    readonly Keyboard keyboard = new();
    Action<Keys>? takeKey; // waiting for a new key to be pressed
    Action? next; // what to do in the next Tick: a teleport has to wait for the game
    Keys repeating;
    readonly Stopwatch sinceRepeat = new();
    bool repeated;
    bool controlOff; // the player's, while typing
    readonly MenuPage main = new("GTRunIV"), courses = new("Courses");

    public ModMenu(ModSettings settings, Navigator navigator, Screen screen, Action<bool> setActive, Action discard, Func<bool> isActive, Action measure,
        BridgeConfig config, BridgeHost host, Func<string> bridgeStatus)
    {
        (this.settings, this.navigator, this.screen, this.isActive) = (settings, navigator, screen, isActive);
        (this.config, this.host, this.bridgeStatus) = (config, host, bridgeStatus);
        MenuPage options = new("Options"), incline = new("Incline control"), camera = new("Look around on autopilot"), places = new("Jump to a place"),
            world = new("Weather and time of day"), keys = new("Keys"), advanced = new("Advanced");

        Add(main, MenuItem.Switch("Follow the treadmill", "Your character moves when the belt does.", isActive, setActive));
        Add(main, MenuItem.Switch("Autopilot", "Steers to your course or map waypoint, or along the road if you have neither. Otherwise you steer with the camera.",
            () => navigator.Autopilot, v => navigator.Autopilot = v));
        Add(main, MenuItem.Choice("Autopilot walks on", "Sidewalks: uses the road where there is none. Direct: the shortest way over any ground.",
            () => settings.WalkOn, Saved<WalkOn>(v => settings.WalkOn = v), v => v.ToString(), WalkOn.Roads, WalkOn.Sidewalks, WalkOn.Direct));
        Option(main, "Use crosswalks", "On sidewalks, the autopilot crosses streets at crosswalks where there are any.", () => settings.UseCrosswalks, v => settings.UseCrosswalks = v);
        Option(main, "Path on the minimap", "Dots show where the autopilot is going.", () => settings.ShowPath, v => settings.ShowPath = v);
        SubMenu(main, "Places", "Jump to a place.", places);
        FillPlaces(places);
        SubMenu(main, "Courses", "", courses);
        courses.Opening = () =>
        {
            navigator.Library = CourseLibrary.Load(settings.AllCourseFolders); // the course builder may have saved some
            FillCourses();
        };
        Button(main, "Wander", "Autopilot to one random street corner after another, on the island you are on.", navigator.Wander);
        Button(main, "Stop course or wandering", "", () => { navigator.StopCourse(); navigator.StopWandering(); });
        SubMenu(main, "World", "Weather and time of day.", world);
        Add(world, MenuItem.Choice("Weather", "It stays until you choose another, or give it back to the game.", () => Sky.Current, Sky.SetWeather, v => v, Sky.Weathers));
        Add(world, MenuItem.Choice("Time of day", "The clock runs on from there.", () => Sky.Hour, Sky.SetHour, h => $"{(h + 11) % 12 + 1} {(h < 12 ? "AM" : "PM")}", Enumerable.Range(0, 24).ToArray()));
        SubMenu(main, "Camera", "Look around on autopilot.", camera);
        SubMenu(main, "Incline", "Control the treadmill's incline.", incline);
        SubMenu(main, "Bridge", "Connection to the treadmill.", bridgeMenu);
        SubMenu(main, "Options", "", options);
        SubMenu(options, "Keys", "", keys);
        SubMenu(options, "Advanced", "", advanced);
        Button(main, "Discard this activity", "Deletes the recording of this session. It is otherwise saved when you stop following.", discard);

        Option(incline, "Control the treadmill's incline", "MOVES THE REAL TREADMILL to match the road. Must also be allowed in the Bridge menu.", () => settings.InclineControl, v => settings.InclineControl = v);
        Option(incline, "Practice mode", "Shows incline changes without sending them.", () => settings.InclineDryRun, v => settings.InclineDryRun = v);
        Number(incline, "Lowest incline (%)", "The treadmill never goes below this while incline control is on.", () => settings.InclineMin, v => { settings.InclineMin = v; settings.InclineMax = Math.Max(v, settings.InclineMax); }, 0, 0.5, 1, 1.5, 2, 3);
        Number(incline, "Steepest incline (%)", "", () => settings.InclineMax, v => { settings.InclineMax = v; settings.InclineMin = Math.Min(v, settings.InclineMin); }, 1, 2, 3, 4, 5, 6, 8, 10, 12, 15);
        Number(incline, "Hill strength", "1 matches the slope in the game. 0.5 halves it.", () => settings.InclineScale, v => settings.InclineScale = v, 0.25, 0.5, 0.75, 1, 1.25, 1.5);

        Add(options, MenuItem.Choice("Units", "", () => settings.Units, Saved<Units>(v => settings.Units = v), v => v.ToString(), Units.Imperial, Units.Metric));
        Option(options, "Show speed and distance", "", () => settings.ShowHud, v => settings.ShowHud = v);
        Option(options, "Record activities", "Saves a FIT and a TCX file of each session of a minute or more. Applies from the next session.", () => settings.RecordActivities, v => settings.RecordActivities = v);
        Option(options, "People ignore me", "While the treadmill is moving you.", () => settings.PeopleIgnoreMe, v => settings.PeopleIgnoreMe = v);
        Option(options, "No wanted level", "While the treadmill is moving you.", () => settings.NoWantedLevel, v => settings.NoWantedLevel = v);
        Option(options, "Never fall over", "Cars and bumps will not knock you down while the treadmill is moving you.", () => settings.NoRagdoll, v => settings.NoRagdoll = v);
        Button(options, "Measure the speeds", "Do this once. Stand with 200 m of level, empty ground ahead of you, such as a long straight street at night. Your character walks and runs for half a minute.",
            () => { stack.Close(); measure(); });
        Key(keys, "Follow the treadmill", () => settings.ToggleKey, k => settings.ToggleKey = k);
        Key(keys, "Autopilot", () => settings.AutopilotKey, k => settings.AutopilotKey = k);
        Key(keys, "Menu", () => settings.MenuKey, k => settings.MenuKey = k);
        Key(keys, "Stop", () => settings.StopKey, k => settings.StopKey = k);
        FillBridge();
        FillAdvanced(advanced);

        Option(camera, "Look around on autopilot", "Now and then the camera slowly glances left, right or up. Move the camera yourself to take over.", () => settings.LookAround, v => settings.LookAround = v);
        Option(camera, "Look at sights", "Often picks a famous building or landmark nearby, instead of any direction. Something may be in the way.", () => settings.LookAtSights, v => settings.LookAtSights = v);
        Number(camera, "Glance every (seconds)", "", () => settings.LookEvery, v => settings.LookEvery = v, 10, 15, 20, 30, 40, 60);
        Number(camera, "Look for (seconds)", "", () => settings.LookHold, v => settings.LookHold = v, 1, 2, 3, 5, 8, 10);
        Number(camera, "Angle to the sides", "In degrees.", () => settings.LookSideAngle, v => settings.LookSideAngle = v, 0, 15, 30, 45, 60, 90);
        Number(camera, "Angle up", "In degrees.", () => settings.LookUpAngle, v => settings.LookUpAngle = v, 0, 10, 15, 20, 30);
        Add(camera, MenuItem.Choice("Distance (metres)", "How far behind your character the camera is on autopilot. Normal: like the game's own camera, up to 6 m. First person: just in front of the head.",
            () => settings.LookDistance, Saved<double>(v => settings.LookDistance = v), v => v < 0 ? "First person" : v == 0 ? "Normal" : Show(v), -1, 0, 2, 2.5, 3, 3.5, 4, 5, 6));
        Number(camera, "Mouse speed in first person", "Moving the mouse turns the view. It looks ahead again when you leave it alone.", () => settings.LookMouseSpeed, v => settings.LookMouseSpeed = v, 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4);
        Option(camera, "Invert up and down in first person", "", () => settings.LookInvert, v => settings.LookInvert = v);
    }

    // --- keys ----------------------------------------------------------------------------

    /// The number pad, as the game's phone uses the arrow keys. Those work too, and are what the number pad sends without Num Lock.
    static MenuKey? Navigation(Keys key) => key switch
    {
        Keys.NumPad8 or Keys.Up => MenuKey.Up,
        Keys.NumPad2 or Keys.Down => MenuKey.Down,
        Keys.NumPad4 or Keys.Left => MenuKey.Left,
        Keys.NumPad6 or Keys.Right => MenuKey.Right,
        Keys.NumPad5 or Keys.Clear or Keys.Enter => MenuKey.Choose,
        Keys.NumPad0 or Keys.Insert or Keys.Back => MenuKey.Back,
        _ => null,
    };

    /// Returns true if the menu has used this key.
    public bool TakeKey(Keys key, bool shift, bool control, bool alt)
    {
        if (stack.Entry is { } entry)
        {
            if (key == Keys.Enter) stack.EndEntry(true);
            else if (key == Keys.Delete) stack.EndEntry(false);
            else if (key == Keys.Back) entry.Erase();
            else if (key == Keys.V && control && !alt) entry.Add(Keyboard.Clipboard());
            else entry.Add(keyboard.Text(key, shift, control, alt));
            return true;
        }
        if (stack.Current == null) return false;
        if (Navigation(key) is { } move)
        {
            takeKey = null;
            stack.Press(move);
            (repeating, repeated) = (move is MenuKey.Choose or MenuKey.Back ? Keys.None : key, false);
            sinceRepeat.Restart();
            return true;
        }
        if (takeKey == null || key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LButton or Keys.RButton or Keys.MButton) return false;
        var take = takeKey;
        takeKey = null;
        take(key);
        return true;
    }

    public void ReleaseKey(Keys key)
    {
        if (key == repeating) repeating = Keys.None;
    }

    void Repeat()
    {
        if (repeating == Keys.None || stack.Entry != null || Navigation(repeating) is not { } move) return;
        if (sinceRepeat.ElapsedMilliseconds < (repeated ? RepeatMs : RepeatAfterMs)) return;
        repeated = true;
        sinceRepeat.Restart();
        stack.Press(move);
    }

    void Key(MenuPage menu, string title, Func<Keys> get, Action<Keys> set)
    {
        string note = "";
        var item = new MenuItem(title, "Choose it, then press the new key. Press the old one to keep it.") { Value = () => note == "" ? get().ToString() : note };
        item.Chosen = () =>
        {
            note = "Press a key...";
            takeKey = key =>
            {
                bool taken = new[] { settings.ToggleKey, settings.AutopilotKey, settings.MenuKey, settings.StopKey }.Contains(key) && key != get();
                // The bridge listens for its own stop key, so only Stop may share it.
                taken |= title != "Stop" && string.Equals(key.ToString(), config.StopKey, StringComparison.OrdinalIgnoreCase);
                note = taken ? $"{get()} ({key} is in use)" : "";
                if (taken) return;
                set(key);
                settings.Save();
            };
        };
        menu.Items.Add(item);
        menu.Opening = () => { note = ""; takeKey = null; } + menu.Opening;
    }

    // --- kinds of items ------------------------------------------------------------------

    static void Add(MenuPage menu, MenuItem item) => menu.Items.Add(item);

    void SubMenu(MenuPage menu, string title, string description, MenuPage to) =>
        menu.Items.Add(new MenuItem(title, description) { Value = () => ">", Chosen = () => stack.Open(to) });

    static void Button(MenuPage menu, string title, string description, Action action) =>
        menu.Items.Add(new MenuItem(title, description) { Chosen = action });

    Action<T> Saved<T>(Action<T> set) => v => { set(v); settings.Save(); };

    void Option(MenuPage menu, string title, string description, Func<bool> get, Action<bool> set) =>
        menu.Items.Add(MenuItem.Switch(title, description, get, Saved(set)));

    void Number(MenuPage menu, string title, string description, Func<double> get, Action<double> set, params double[] choices) =>
        menu.Items.Add(MenuItem.Choice(title, description, get, Saved(set), Show, choices));

    static string Show(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// An option that is typed. set returns false to refuse the text.
    void Text(MenuPage menu, string title, string description, Func<string> get, Func<string, bool> set, bool secret = false)
    {
        string note = "";
        menu.Items.Add(new MenuItem(title, description)
        {
            Value = () => note == "" ? Short(get()) : note,
            Chosen = () =>
            {
                // The controls are off while the user types, so the character could not react to the belt.
                if (isActive()) { note = "Stop following first"; return; }
                note = "";
                stack.Ask(new MenuEntry(title, secret ? "" : get(), secret, typed =>
                {
                    if (typed == "") return;
                    if (set(typed)) settings.Save();
                    else note = "Not valid";
                }));
            },
        });
    }

    static string Short(string text) => text.Length > 20 ? "..." + text.Substring(text.Length - 17) : text;

    // --- pages ---------------------------------------------------------------------------

    void FillAdvanced(MenuPage menu)
    {
        void SetFolders(string folders)
        {
            settings.CourseFolders = folders;
            navigator.Library = CourseLibrary.Load(settings.AllCourseFolders);
        }
        Text(menu, "More course folders", "Separate several with semicolons.", () => settings.CourseFolders, t => Set(() => SetFolders(t)));
        Button(menu, "Forget the extra course folders", "The courses that come with the mod stay.", () =>
        {
            SetFolders("");
            settings.Save();
        });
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

    void FillPlaces(MenuPage menu)
    {
        foreach (var place in Place.All)
            menu.Items.Add(new MenuItem(place.Name, "Takes you there. A course you are on ends, and can be resumed. Going to an island that the story has not opened yet makes the police chase you.")
            {
                Value = () => place.Area,
                Chosen = () => next = () => navigator.JumpTo(place),
            });
    }

    void FillCourses()
    {
        courses.Items.Clear();
        courses.Items.Add(MenuItem.Switch("Show all courses", "Include those not marked as suitable for running.", () => settings.ShowAllCourses, v =>
        {
            settings.ShowAllCourses = v;
            settings.Save();
            FillCourses();
        }));
        foreach (var course in navigator.Library.Courses.Where(c => c.ForRunning || settings.ShowAllCourses))
        {
            int saved = navigator.SavedProgress(course), count = course.WayPointList.Count;
            if (saved > 0 && saved < count) courses.Items.Add(CourseItem(course, saved, $"Resume at {saved + 1}/{count}"));
            courses.Items.Add(CourseItem(course, 0, saved > 0 ? "Start again" : $"{count} waypoints"));
        }
        if (courses.Items.Count == 1) courses.Items.Add(new MenuItem("No courses found", "Install the mod again to get them."));
    }

    MenuItem CourseItem(Course course, int index, string note) =>
        new(course.Name, course.Description) { Value = () => note, Chosen = () => next = () => navigator.StartCourse(course, index) };

    public void Hide()
    {
        stack.Close();
        takeKey = null;
        SetControl();
    }

    public void Toggle()
    {
        if (stack.Current != null) Hide();
        else stack.Open(main);
    }

    /// Call on every tick.
    public void Process()
    {
        Repeat();
        if (next is { } action)
        {
            next = null;
            stack.Close();
            screen.Menu(stack);
            action();
        }
        UpdateBridge();
        SetControl();
        screen.Menu(stack);
    }

    /// Otherwise the character would react to what is typed.
    void SetControl()
    {
        bool typing = stack.Entry != null;
        if (typing == controlOff) return;
        if (typing && !Natives.Player.CanControlCharacter) return; // it is off already, and not ours to turn on
        controlOff = typing;
        Natives.Player.CanControlCharacter = !typing;
    }
}

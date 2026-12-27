using System;
using System.Collections.Generic;
using System.Linq;
using GTRunV.Core;
using LemonUI;
using LemonUI.Menus;

namespace GTRunV;

public sealed class ModMenu
{
    readonly ObjectPool pool = new();
    readonly ModSettings settings;
    readonly Navigator navigator;
    readonly NativeMenu main = Menu("GTRunV", "Treadmill mod");
    readonly NativeMenu courses = Menu("Courses", "Courses");
    bool refillCourses;
    readonly NativeCheckboxItem follow = new("Follow the treadmill", "Your character moves when the belt does.");
    readonly NativeCheckboxItem autopilot = new("Autopilot", "Steers to your course or map waypoint, or along the road if you have neither. Otherwise you steer with the camera.");

    public ModMenu(ModSettings settings, Navigator navigator, Action<bool> setActive, Action discard)
    {
        this.settings = settings;
        this.navigator = navigator;
        var options = Menu("Options", "Options");
        var incline = Menu("Incline", "Incline control");
        foreach (var menu in new[] { main, courses, options, incline }) pool.Add(menu);

        main.Add(follow);
        follow.Activated += (_, _) => setActive(follow.Checked);
        main.Add(autopilot);
        autopilot.Activated += (_, _) => navigator.Autopilot = autopilot.Checked;
        var walkOn = new NativeListItem<WalkOn>("Autopilot walks on", "Sidewalks: uses the road where there is none. Direct: the shortest way over any ground.",
            WalkOn.Roads, WalkOn.Sidewalks, WalkOn.Direct) { SelectedItem = settings.WalkOn };
        walkOn.ItemChanged += (_, e) => { settings.WalkOn = e.Object; settings.Save(); };
        main.Add(walkOn);
        Option(main, "Look around on autopilot", "Every 30 to 40 seconds the camera slowly turns left, right, up or ahead. Move the camera yourself to take over.", settings.LookAround, v => settings.LookAround = v);
        main.AddSubMenu(courses);
        courses.Shown += (_, _) => refillCourses = true;
        Button(main, "Wander", "Autopilot to one random place after another.", navigator.Wander);
        Button(main, "Stop course or wandering", "", () => { navigator.StopCourse(); navigator.StopWandering(); });
        main.AddSubMenu(incline);
        main.AddSubMenu(options);
        Button(main, "Discard this activity", "Deletes the recording of this session. It is otherwise saved when you stop following.", discard);

        Option(incline, "Control the treadmill's incline", "MOVES THE REAL TREADMILL to match the road. Must also be enabled in the bridge.", settings.InclineControl, v => settings.InclineControl = v);
        Option(incline, "Practice mode", "Shows incline changes without sending them.", settings.InclineDryRun, v => settings.InclineDryRun = v);
        Number(incline, "Steepest incline (%)", "", settings.InclineMax, v => settings.InclineMax = Math.Max(v, settings.InclineMin), 1, 2, 3, 4, 5, 6, 8, 10, 12, 15);
        Number(incline, "Hill strength", "1 matches the slope in the game. 0.5 halves it.", settings.InclineScale, v => settings.InclineScale = v, 0.25, 0.5, 0.75, 1, 1.25, 1.5);

        var units = new NativeListItem<Units>("Units", Units.Imperial, Units.Metric) { SelectedItem = settings.Units };
        units.ItemChanged += (_, e) => { settings.Units = e.Object; settings.Save(); };
        options.Add(units);
        Option(options, "Show speed and distance", "", settings.ShowHud, v => settings.ShowHud = v);
        Option(options, "Record activities", "Saves a FIT file of each session of a minute or more. Applies from the next session.", settings.RecordActivities, v => settings.RecordActivities = v);
        Option(options, "People ignore me", "While the treadmill is moving you.", settings.PeopleIgnoreMe, v => settings.PeopleIgnoreMe = v);
        Option(options, "No wanted level", "While the treadmill is moving you.", settings.NoWantedLevel, v => settings.NoWantedLevel = v);
        Option(options, "Never fall over", "Cars and bumps will not knock you down while the treadmill is moving you.", settings.NoRagdoll, v => settings.NoRagdoll = v);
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
        if (items.Count == 1) items.Add(new NativeItem("No courses found", "Run deploy.ps1 to install them.") { Enabled = false });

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
        pool.Process();
    }
}

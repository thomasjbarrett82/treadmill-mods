using System;
using GTRunV.Core;
using LemonUI;
using LemonUI.Menus;

namespace GTRunV;

public sealed class ModMenu
{
    readonly ObjectPool pool = new();
    readonly NativeMenu main = new("GTRunV", "Treadmill mod");
    readonly NativeCheckboxItem follow = new("Follow the treadmill", "Your character moves when the belt does.");

    public ModMenu(ModSettings settings, Action<bool> setActive)
    {
        pool.Add(main);
        main.MouseBehavior = MenuMouseBehavior.Disabled;
        main.Add(follow);
        follow.Activated += (_, _) => setActive(follow.Checked);

        var units = new NativeListItem<Units>("Units", Units.Imperial, Units.Metric) { SelectedItem = settings.Units };
        units.ItemChanged += (_, e) => { settings.Units = e.Object; settings.Save(); };
        main.Add(units);

        void Option(string title, string description, bool value, Action<bool> set)
        {
            var item = new NativeCheckboxItem(title, description, value);
            item.CheckboxChanged += (_, _) => { set(item.Checked); settings.Save(); };
            main.Add(item);
        }
        Option("Show speed and distance", "", settings.ShowHud, v => settings.ShowHud = v);
        Option("People ignore me", "While the treadmill is moving you.", settings.PeopleIgnoreMe, v => settings.PeopleIgnoreMe = v);
        Option("No wanted level", "While the treadmill is moving you.", settings.NoWantedLevel, v => settings.NoWantedLevel = v);
        Option("Never fall over", "Cars and bumps will not knock you down while the treadmill is moving you.", settings.NoRagdoll, v => settings.NoRagdoll = v);
    }

    public bool Open => pool.AreAnyVisible;

    public void Toggle()
    {
        if (Open) pool.HideAll();
        else main.Visible = true;
    }

    public void Process(bool active)
    {
        follow.Checked = active; // it can also change by key
        pool.Process();
    }
}

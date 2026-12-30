using System;
using System.Collections.Generic;
using System.Linq;

namespace RedDeadRun2.Core;

/// One line of a menu. Everything shown is asked for again each time, so it is never out of date.
public sealed class MenuItem
{
    public MenuItem(string title, string description = "") => (Title, Description) = (title, () => description);
    public string Title { get; }
    public Func<string> Description { get; set; }
    /// Shown on the right.
    public Func<string> Value { get; set; } = () => "";
    public Action? Chosen { get; set; }
    /// Called with -1 or 1 for the keys to the left and right.
    public Action<int>? Changed { get; set; }

    /// One of several values. Any other value it has now, such as one from the file, is offered too.
    public static MenuItem Choice<T>(string title, string description, Func<T> get, Action<T> set, Func<T, string> show, params T[] choices)
    {
        void Change(int by)
        {
            var all = choices.ToList();
            T now = get();
            if (!all.Contains(now)) all = now is IComparable ? all.Append(now).OrderBy(v => v).ToList() : all.Prepend(now).ToList();
            set(all[(all.IndexOf(now) + by + all.Count) % all.Count]);
        }
        return new MenuItem(title, description) { Value = () => $"< {show(get())} >", Changed = Change, Chosen = () => Change(1) };
    }

    public static MenuItem Switch(string title, string description, Func<bool> get, Action<bool> set) =>
        new(title, description) { Value = () => get() ? "On" : "Off", Chosen = () => set(!get()), Changed = _ => set(!get()) };
}

public sealed class MenuPage
{
    public MenuPage(string title) => Title = title;
    public string Title { get; }
    public List<MenuItem> Items { get; } = new();
    public int Selected { get; set; }
    /// Called each time it is opened, for example to fill it.
    public Action? Opening { get; set; }
}

/// Text being typed.
public sealed class MenuEntry
{
    const int Longest = 250;
    readonly Action<string> done;
    public MenuEntry(string title, string text, bool secret, Action<string> done) => (Title, Text, Secret, this.done) = (title, text, secret, done);
    public string Title { get; }
    public string Text { get; private set; }
    public bool Secret { get; }
    public string Shown => Secret ? new string('*', Text.Length) : Text;
    public void Add(string more) => Text = new string((Text + new string(more.Where(c => !char.IsControl(c)).ToArray())).Take(Longest).ToArray());
    public void Erase() => Text = Text.Length == 0 ? "" : Text.Substring(0, Text.Length - 1);
    public void Accept() => done(Text.Trim());
}

public enum MenuKey { Up, Down, Left, Right, Choose, Back }

/// The open menus, one on top of the other.
public sealed class MenuStack
{
    readonly List<MenuPage> open = new();
    public MenuPage? Current => open.LastOrDefault();
    public MenuEntry? Entry { get; private set; }

    public void Open(MenuPage page)
    {
        page.Opening?.Invoke();
        page.Selected = Math.Max(0, Math.Min(page.Selected, page.Items.Count - 1));
        open.Add(page);
    }

    public void Close()
    {
        open.Clear();
        Entry = null;
    }

    public void Ask(MenuEntry entry) => Entry = entry;

    public void EndEntry(bool accept)
    {
        var entry = Entry;
        Entry = null;
        if (accept) entry?.Accept();
    }

    public void Press(MenuKey key)
    {
        if (Current is not { } page) return;
        if (key == MenuKey.Back) { open.RemoveAt(open.Count - 1); return; }
        if (page.Items.Count == 0) return;
        page.Selected = Math.Min(page.Selected, page.Items.Count - 1);
        var item = page.Items[page.Selected];
        if (key is MenuKey.Up or MenuKey.Down) page.Selected = (page.Selected + (key == MenuKey.Up ? -1 : 1) + page.Items.Count) % page.Items.Count;
        else if (key == MenuKey.Choose) item.Chosen?.Invoke();
        else item.Changed?.Invoke(key == MenuKey.Left ? -1 : 1);
    }

    /// The first of the lines to show, so that the selected one is among them.
    public static int FirstLine(int selected, int count, int rows) => Math.Max(0, Math.Min(selected - rows / 2, count - rows));
}

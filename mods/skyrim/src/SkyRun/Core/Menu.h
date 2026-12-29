#pragma once

#include <functional>
#include <vector>

#include "Core/Basics.h"

namespace SkyRun
{
    /// One line of a menu. Everything shown is asked for again each time, so it is never out of date.
    struct MenuItem
    {
        std::string title;
        std::function<std::string()> description = [] { return std::string(); };
        /// Shown on the right.
        std::function<std::string()> value = [] { return std::string(); };
        std::function<void()> chosen;
        /// Called with -1 or 1 for the keys to the left and right.
        std::function<void(int)> changed;

        MenuItem(std::string title, std::string description) : title(std::move(title)), description([d = std::move(description)] { return d; }) {}

        /// One of several values. Any other value it has now, such as one from the file, is offered too.
        template <class T>
        static MenuItem Choice(std::string title, std::string description, std::function<T()> get, std::function<void(T)> set, std::function<std::string(const T&)> show, std::vector<T> choices)
        {
            MenuItem item(std::move(title), std::move(description));
            item.value = [=] { return "< " + show(get()) + " >"; };
            item.changed = [=](int by) {
                auto all = choices;
                T now = get();
                if (std::ranges::find(all, now) == all.end()) all.insert(std::ranges::find_if(all, [&](const T& t) { return now < t; }), now);
                int count = int(all.size()), at = int(std::ranges::find(all, now) - all.begin());
                set(all[size_t((at + by + count) % count)]);
            };
            item.chosen = [change = item.changed] { change(1); };
            return item;
        }

        static MenuItem Switch(std::string title, std::string description, std::function<bool()> get, std::function<void(bool)> set);
    };

    struct MenuPage
    {
        explicit MenuPage(std::string title) : title(std::move(title)) {}
        std::string title;
        std::vector<MenuItem> items;
        int selected = 0;
        /// Called each time it is opened, for example to fill it.
        std::function<void()> opening;
    };

    /// Text being typed.
    class MenuEntry
    {
    public:
        MenuEntry(std::string title, const std::string& text, bool secret, std::function<void(std::string)> done)
            : title(std::move(title)), secret(secret), text(Text::Wide(text)), done(std::move(done)) {}
        const std::string title;
        const bool secret;
        std::string Shown() const { return secret ? std::string(text.size(), '*') : Text::Utf8(std::wstring_view(text)); }
        void Add(std::wstring_view more);
        void Erase() { if (!text.empty()) text.pop_back(); }
        void Accept() const { done(Text::Trim(Text::Utf8(std::wstring_view(text)))); }

    private:
        std::wstring text;
        std::function<void(std::string)> done;
    };

    enum class MenuKey { Up, Down, Left, Right, Choose, Back };

    /// The open menus, one on top of the other. The pages belong to someone else.
    class MenuStack
    {
    public:
        MenuPage* Current() const { return open.empty() ? nullptr : open.back(); }
        MenuEntry* Entry() const { return entry.get(); }
        void Open(MenuPage& page);
        void Close() { open.clear(), entry.reset(); }
        void Ask(MenuEntry e) { entry = std::make_shared<MenuEntry>(std::move(e)); }
        void EndEntry(bool accept);
        void Press(MenuKey key);
        /// The first of the lines to show, so that the selected one is among them.
        static int FirstLine(int selected, int count, int rows) { return std::max(0, std::min(selected - rows / 2, count - rows)); }

    private:
        std::vector<MenuPage*> open;
        std::shared_ptr<MenuEntry> entry;
    };
}

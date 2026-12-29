#include "Core/Menu.h"

namespace WitcherRun
{
    MenuItem MenuItem::Switch(std::string title, std::string description, std::function<bool()> get, std::function<void(bool)> set)
    {
        MenuItem item(std::move(title), std::move(description));
        item.value = [get] { return get() ? "On" : "Off"; };
        item.chosen = [get, set] { set(!get()); };
        item.changed = [get, set](int) { set(!get()); };
        return item;
    }

    void MenuStack::Open(MenuPage& page)
    {
        if (page.opening) page.opening();
        page.selected = std::max(0, std::min(page.selected, int(page.items.size()) - 1));
        open.push_back(&page);
    }

    void MenuStack::Press(MenuKey key)
    {
        auto page = Current();
        if (!page) return;
        if (key == MenuKey::Back) { open.pop_back(); return; }
        int count = int(page->items.size());
        if (count == 0) return;
        page->selected = std::min(page->selected, count - 1);
        // Copies, as an item may fill its own page again.
        auto chosen = page->items[size_t(page->selected)].chosen;
        auto changed = page->items[size_t(page->selected)].changed;
        if (key == MenuKey::Up || key == MenuKey::Down) page->selected = (page->selected + (key == MenuKey::Up ? -1 : 1) + count) % count;
        else if (key == MenuKey::Choose) { if (chosen) chosen(); }
        else if (changed) changed(key == MenuKey::Left ? -1 : 1);
    }
}

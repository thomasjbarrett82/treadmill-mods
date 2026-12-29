#include "Core/Menu.h"
#include "Test.h"

using namespace SkyRun;

TEST("Moves through menus and back")
{
    MenuPage main("Main"), sub("Sub");
    MenuStack stack;
    int chosen = 0;
    MenuItem a("a", ""), b("b", ""), c("c", "");
    a.chosen = [&] { chosen++; };
    b.chosen = [&] { stack.Open(sub); };
    main.items = { a, b };
    sub.items = { c };
    stack.Press(MenuKey::Down); // closed: nothing happens
    stack.Open(main);
    stack.Press(MenuKey::Choose);
    EQUAL(1, chosen);
    stack.Press(MenuKey::Left); // has no values
    stack.Press(MenuKey::Up);   // round to the last
    EQUAL(1, main.selected);
    stack.Press(MenuKey::Choose);
    CHECK(stack.Current() == &sub);
    stack.Press(MenuKey::Choose); // does nothing
    stack.Press(MenuKey::Back);
    CHECK(stack.Current() == &main);
    stack.Press(MenuKey::Back);
    CHECK(!stack.Current());
}

TEST("Offers a value from the file among the choices")
{
    double value = 7;
    auto item = MenuItem::Choice<double>("x", "", [&] { return value; }, [&](double v) { value = v; }, [](const double& v) { return Text::Show(v); }, { 5, 10, 20 });
    EQUAL("< 7 >", item.value());
    item.changed(1);
    EQUAL(10.0, value);
    value = 7;
    item.changed(-1);
    EQUAL(5.0, value);
    item.changed(-1);
    EQUAL(20.0, value);
    item.chosen();
    EQUAL(5.0, value);
}

TEST("An item may fill its own page again")
{
    MenuPage page("Page");
    bool all = false;
    std::function<void()> fill = [&] {
        page.items.clear();
        page.items.push_back(MenuItem::Switch("All", "", [&] { return all; }, [&](bool on) { all = on; fill(); }));
        if (all) page.items.emplace_back("more", "");
    };
    page.opening = fill;
    MenuStack stack;
    stack.Open(page);
    stack.Press(MenuKey::Choose);
    EQUAL(size_t(2), page.items.size());
    stack.Press(MenuKey::Down);
    EQUAL(1, page.selected);
}

TEST("Takes typed text, and hides secrets")
{
    MenuStack stack;
    std::string typed = "nothing";
    stack.Ask({ "Title", "ab", true, [&](std::string text) { typed = text; } });
    stack.Entry()->Add(L"c\r\n\x00E9 ");
    EQUAL("*****", stack.Entry()->Shown());
    stack.Entry()->Erase();
    stack.EndEntry(true);
    EQUAL("abc\xC3\xA9", typed);
    CHECK(!stack.Entry());
    stack.Ask({ "Title", "", false, [&](std::string text) { typed = text; } });
    stack.EndEntry(false);
    EQUAL("abc\xC3\xA9", typed);
}

TEST("Scrolls so that the selected line shows")
{
    EQUAL(0, MenuStack::FirstLine(3, 5, 10));
    EQUAL(0, MenuStack::FirstLine(2, 50, 10));
    EQUAL(20, MenuStack::FirstLine(25, 50, 10));
    EQUAL(40, MenuStack::FirstLine(49, 50, 10));
}

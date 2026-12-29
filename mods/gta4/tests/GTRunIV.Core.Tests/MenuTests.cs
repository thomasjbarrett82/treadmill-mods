using System.Collections.Generic;
using System.Linq;
using GTRunIV.Core;
using Xunit;

public class MenuTests
{
    [Fact]
    public void Moves_around_and_changes_values()
    {
        double number = 7;
        bool on = false;
        var log = new List<string>();
        var sub = new MenuPage("Sub");
        var page = new MenuPage("Main");
        page.Items.Add(MenuItem.Choice("Number", "", () => number, v => number = v, v => v + "%", 5, 10));
        page.Items.Add(MenuItem.Switch("Switch", "", () => on, v => on = v));
        page.Items.Add(new MenuItem("Open") { Chosen = () => log.Add("chosen") });
        var menu = new MenuStack();
        menu.Press(MenuKey.Down); // nothing is open
        menu.Open(page);
        Assert.Equal("< 7% >", page.Items[0].Value());
        menu.Press(MenuKey.Right); // from 7, which is not in the list
        Assert.Equal(10, number);
        menu.Press(MenuKey.Right);
        Assert.Equal(5, number);
        menu.Press(MenuKey.Left);
        Assert.Equal(10, number);
        menu.Press(MenuKey.Down);
        menu.Press(MenuKey.Choose);
        Assert.True(on);
        menu.Press(MenuKey.Up);
        menu.Press(MenuKey.Up); // round to the last
        menu.Press(MenuKey.Right); // has no values
        menu.Press(MenuKey.Choose);
        Assert.Equal(new[] { "chosen" }, log);
        menu.Open(sub);
        menu.Press(MenuKey.Choose); // empty
        menu.Press(MenuKey.Back);
        Assert.Same(page, menu.Current);
        menu.Press(MenuKey.Back);
        Assert.Null(menu.Current);
    }

    [Fact]
    public void Takes_typed_text()
    {
        string got = "";
        var menu = new MenuStack();
        menu.Ask(new MenuEntry("Code", "a", true, t => got = t));
        menu.Entry!.Add("bc\r\n");
        menu.Entry.Erase();
        Assert.Equal("**", menu.Entry.Shown);
        menu.EndEntry(true);
        Assert.Equal("ab", got);
        menu.Ask(new MenuEntry("Code", "", false, t => got = t));
        menu.Entry!.Add(new string('x', 999));
        Assert.Equal(250, menu.Entry.Text.Length);
        menu.EndEntry(false);
        Assert.Equal("ab", got);
        Assert.Null(menu.Entry);
    }

    [Theory]
    [InlineData(0, 5, 10, 0)]
    [InlineData(0, 50, 10, 0)]
    [InlineData(25, 50, 10, 20)]
    [InlineData(49, 50, 10, 40)]
    public void Shows_the_lines_around_the_selected_one(int selected, int count, int rows, int first) =>
        Assert.Equal(first, MenuStack.FirstLine(selected, count, rows));

    static Spot S(double x, double y) => new(x, y, 0);

    [Fact]
    public void Dots_stay_put_while_walking_and_follow_a_new_way()
    {
        var crumbs = new Breadcrumbs(4);
        List<Spot> From(double x) => new() { S(x, 0), S(90, 0), S(90, 500) };
        Assert.True(crumbs.Update(From(0)));
        Assert.Equal(new[] { (25.0, 0.0), (50, 0), (75, 0), (90, 10) }, crumbs.Dots.Select(d => (d.X, d.Y)));
        Assert.False(crumbs.Update(From(10)));
        Assert.True(crumbs.Update(From(20))); // passes one, so another is added at the end
        Assert.Equal(new[] { (50.0, 0.0), (75, 0), (90, 10), (90, 35) }, crumbs.Dots.Select(d => (d.X, d.Y)));
        Assert.True(crumbs.Update(new[] { S(20, 0), S(20, 60) }));
        Assert.Equal(new[] { (20.0, 25.0), (20, 50) }, crumbs.Dots.Select(d => (d.X, d.Y)));
        Assert.True(crumbs.Clear());
        Assert.False(crumbs.Clear());
        Assert.False(crumbs.Update(new[] { S(1, 1), S(1, 1) }));
    }

    static SpeedTest Walk(double jogMph, double slowness)
    {
        var test = new SpeedTest();
        double x = 0;
        for (int i = 0; i < 100000 && !test.Done; i++)
        {
            double mph = test.Gait == Gait.Walk ? 3.5 : test.Gait == Gait.Jog ? jogMph : 16;
            x += mph / PaceSelector.MphPerMps * (test.Rate < 1 ? slowness : 1) * 0.02;
            test.Update(0.02, x, 5);
        }
        return test;
    }

    [Fact]
    public void Speed_test_measures_each_gait()
    {
        var test = Walk(9, 0.6);
        Assert.Equal((3.5, 9.0, 16.0), (System.Math.Round(test.Walk, 1), System.Math.Round(test.Jog, 1), System.Math.Round(test.Sprint, 1)));
        Assert.Null(test.Problem);
        Assert.True(test.Proportional);
        Assert.Equal(7, test.Csv.Split('\n').Count(l => l != ""));
        Assert.NotNull(Walk(3.5, 0.6).Problem);
        Assert.False(Walk(9, 1).Proportional);
    }
}

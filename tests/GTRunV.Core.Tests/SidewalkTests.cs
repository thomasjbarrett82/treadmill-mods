using System;
using System.Linq;
using GTRunV.Core;
using Xunit;

public class SidewalkTests
{
    static Spot S(double x, double y) => new(x, y, 0);

    /// Two streets crossing at (0, 0), 10 m wide, with crosswalks 12 m from the middle on each arm.
    static StreetMap Junction(params string[] arms)
    {
        var map = new StreetMap();
        map.AddStreet(S(-100, 0), S(0, 0)); map.AddStreet(S(0, 0), S(100, 0));
        map.AddStreet(S(0, -100), S(0, 0)); map.AddStreet(S(0, 0), S(0, 100));
        if (arms.Contains("north")) map.AddCrosswalk(1, S(-8, 12), 2, S(8, 12));
        if (arms.Contains("east")) map.AddCrosswalk(3, S(12, 8), 4, S(12, -8));
        if (arms.Contains("south")) map.AddCrosswalk(5, S(8, -12), 6, S(-8, -12));
        return map;
    }

    [Fact]
    public void Crosses_side_streets_at_the_crosswalk()
    {
        var via = Junction("north", "east", "south").Via(S(-30, 7), S(30, 7));
        Assert.Equal(new[] { (-8.0, 12.0, Surface.Sidewalk), (8.0, 12.0, Surface.Crosswalk) }, via.Select(s => (s.X, s.Y, s.Surface)));
    }

    [Fact]
    public void Uses_two_crosswalks_to_the_opposite_corner()
    {
        var map = Junction("north", "east");
        var from = S(-20, 7);
        var to = S(20, -7);
        var via = map.Via(from, to);
        Assert.Equal(new[] { Surface.Sidewalk, Surface.Crosswalk, Surface.Sidewalk, Surface.Crosswalk }, via.Select(s => s.Surface));
        var all = new[] { from }.Concat(via).Append(to).ToList();
        for (int i = 1; i < all.Count; i++)
            if (all[i].Surface != Surface.Crosswalk) Assert.False(map.CrossesStreet(all[i - 1], all[i]));
    }

    [Fact]
    public void Goes_straight_when_no_street_or_no_crosswalk()
    {
        Assert.Empty(Junction("north").Via(S(-60, 7), S(-20, 7)));
        Assert.Empty(Junction().Via(S(-30, 7), S(30, 7)));
        var far = Junction();
        far.AddCrosswalk(1, S(-8, 90), 2, S(8, 90)); // too far out of the way
        Assert.Empty(far.Via(S(-10, 7), S(10, 7)));
    }

    [Fact]
    public void Follows_a_crosswalk_in_two_parts()
    {
        var map = Junction();
        map.AddCrosswalk(1, S(-8, 12), 2, S(1, 12));
        map.AddCrosswalk(2, S(1, 12), 3, S(8, 12));
        Assert.Contains(map.Via(S(-30, 7), S(30, 7)), s => s.X == 8 && s.Y == 12);
    }

    [Fact]
    public void Plan_walks_right_to_the_crosswalk_and_never_skips_it()
    {
        var plan = new SidewalkPlan();
        plan.Add(S(10, 0), 10, false);
        plan.Add(S(20, 0), 20, false);
        plan.Add(S(25, 5), 30, true);
        plan.Add(S(25, 15).On(Surface.Crosswalk), 30, true);
        plan.Add(S(40, 15), 40, false);
        Assert.Equal(20, plan.Next(0, 0, 0, 22, 0)!.Value.X);
        Assert.Equal(5, plan.Next(18, 0, 18, 22, 1)!.Value.Y);
        Assert.Equal(5, plan.Next(22, 0, 35, 22, 2)!.Value.Y); // even though the road position is past it
        Assert.Equal(Surface.Crosswalk, plan.Next(25, 4, 35, 22, 3)!.Value.Surface);
        Assert.Equal(40, plan.Next(25, 14, 35, 22, 9)!.Value.X);
        Assert.Null(plan.Next(40, 15, 41, 22, 12));

        plan.Add(S(100, 100), 50, true); // cannot be reached
        Assert.NotNull(plan.Next(40, 15, 41, 22, 20));
        Assert.Null(plan.Next(40, 15, 41, 22, 61));
    }

    [Fact]
    public void Places_are_all_over_the_map_and_named_once()
    {
        Assert.Equal(Place.All.Count, Place.All.Select(p => p.Name).Distinct().Count());
        Assert.All(Place.All, p => { Assert.InRange(p.At.X, -3500, 4000); Assert.InRange(p.At.Y, -3500, 7000); Assert.InRange(p.At.Z, 1, 800); });
        Assert.True(Place.All.Select(p => p.Area).Distinct().Count() >= 5);
    }
}

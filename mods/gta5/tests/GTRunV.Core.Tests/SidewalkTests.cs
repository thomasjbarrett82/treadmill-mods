using System;
using System.IO;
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

    }

    [Fact]
    public void Plan_skips_a_spot_that_gets_no_nearer()
    {
        var plan = new SidewalkPlan();
        plan.Add(S(5, 0), 5, true); // behind a pole: the walker stops 3 m short
        plan.Add(S(5, 15), 20, true);
        double skippedAt = 0;
        for (double t = 0; t < 10 && skippedAt == 0; t += 0.1)
            if (plan.Next(2, 0, 2, 20, t)!.Value.Y == 15) skippedAt = t;
        Assert.InRange(skippedAt, 5.9, 6.2);

        // Standing still because the belt stopped does not count.
        plan = new SidewalkPlan();
        plan.Add(S(5, 0), 5, true);
        Assert.NotNull(plan.Next(2, 0, 2, 20, 0));
        Assert.NotNull(plan.Next(2, 0, 2, 20, 60));
    }

    [Fact]
    public void Plan_moves_on_from_a_spot_it_stands_on()
    {
        // At a corner the road position can lag behind. The next spot is more than the lookahead away.
        var plan = new SidewalkPlan();
        plan.Add(S(10, 0), 10, false);
        plan.Add(S(10, 35), 45, false);
        Assert.Equal(35, plan.Next(10, 1, 2, 20, 0)!.Value.Y);
    }

    [Fact]
    public void Plan_turns_off_at_the_crosswalk_instead_of_coming_back_to_it()
    {
        // Along the south side of a street, then over it. The crosswalk is at x = 10; the plan already went on to 30.
        var map = new StreetMap();
        map.AddStreet(S(-100, 0), S(100, 0));
        map.AddCrosswalk(1, S(10, -8), 2, S(10, 8));
        var plan = new SidewalkPlan();
        foreach (int x in new[] { 0, 10, 20, 30 }) plan.Add(S(x, -7), x + 50, false);
        plan.AddAcross(map, S(-10, -7), S(30, -7), S(30, 7), 90);
        double px = -10, py = -7, furthest = -10, walked = 0;
        for (double t = 0; t < 200 && plan.Next(px, py, 0, 20, t) is { } to; t += 0.5)
        {
            double d = Math.Max(new Spot(px, py, 0).DistanceTo(to), 0.01), step = Math.Min(0.7, d);
            (px, py) = (px + (to.X - px) / d * step, py + (to.Y - py) / d * step);
            walked += step;
            if (py < 0) furthest = Math.Max(furthest, px);
        }
        Assert.InRange(furthest, 7, 13);
        Assert.InRange(px, 27, 31);
        Assert.InRange(walked, 40, 60);
    }

    [Fact]
    public void Plan_does_not_go_back_and_forth_between_two_spots()
    {
        // From the walk of 29 December: the far spot is 25 m away, just at the limit.
        var plan = new SidewalkPlan();
        plan.Add(S(433.8, 327.3).On(Surface.Road), 930, false);
        plan.Add(S(434.1, 309.4), 940, false);
        Assert.Equal(309.4, plan.Next(432.6, 334.0, 923.4, 20, 0)!.Value.Y);
        Assert.Equal(309.4, plan.Next(432.7, 335.1, 923.4, 20, 1)!.Value.Y);
    }

    [Fact]
    public void Plan_moves_on_from_a_later_spot_it_stands_on()
    {
        // The same walk: 6 s on the spot at (433, 301), because an earlier one had not been reached.
        var plan = new SidewalkPlan();
        plan.Add(S(434.5, 299.0), 960, false);
        plan.Add(S(433.0, 301.0), 970, false);
        plan.Add(S(441.1, 298.6), 980, false);
        Assert.Equal(441.1, plan.Next(433.1, 301.5, 953.5, 20, 0)!.Value.X);
    }

    [Fact]
    public void Plan_does_not_turn_round_to_change_sides()
    {
        var map = new StreetMap();
        map.AddStreet(S(-100, 0), S(100, 0));
        map.AddCrosswalk(1, S(-5, -8), 2, S(-5, 8));
        SidewalkPlan Plan()
        {
            var plan = new SidewalkPlan();
            foreach (int x in new[] { 10, 20 }) plan.Add(S(x, -7), x, false);
            return plan;
        }
        var behind = Plan();
        Assert.False(behind.AddAcross(map, S(0, -7), S(20, -7), S(30, 7), 30, onlyAhead: true));
        Assert.Equal(2, behind.Count);
        map.AddCrosswalk(3, S(25, -8), 4, S(25, 8));
        var ahead = Plan();
        Assert.True(ahead.AddAcross(map, S(0, -7), S(20, -7), S(30, 7), 30, onlyAhead: true));
        Assert.Equal(new[] { 10.0, 20, 25, 25, 30 }, ahead.Ahead.Select(s => s.X));
    }

    [Fact]
    public void Path_on_the_map_keeps_its_shape_with_few_points()
    {
        var line = Enumerable.Range(0, 500).Select(i => S(i * 5, 100 * Math.Sin(i / 20.0))).ToList();
        var few = PathLine.Simplify(line, 60);
        Assert.InRange(few.Count, 10, 60);
        Assert.Equal((line[0], line[499]), (few[0], few[few.Count - 1]));
        Assert.Equal(few.OrderBy(s => s.X), few);
        Assert.Equal(new[] { 0.0, 10, 10 }, PathLine.Simplify(new[] { S(0, 0), S(5, 0), S(10, 0), S(10, 9) }, 60).Select(s => s.X));
        Assert.Single(PathLine.Simplify(new[] { S(1, 1) }, 60));
        Assert.Empty(PathLine.Simplify(Array.Empty<Spot>(), 60));
    }

    [Fact]
    public void Old_activities_are_deleted_and_nothing_else()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gtrunv-" + Guid.NewGuid());
        var now = new DateTime(2027, 2, 1, 12, 0, 0);
        Assert.Equal(0, ActivityFiles.Purge(folder, now)); // no folder yet
        Directory.CreateDirectory(folder);
        try
        {
            string old = ActivityFiles.Name(now.AddDays(-31)), recent = ActivityFiles.Name(now.AddDays(-29));
            foreach (string name in new[] { old + ".fit", old + ".tcx", old + ".txt", old + " best.fit", "my run.fit", recent + ".fit", recent + ".tcx" })
                File.WriteAllText(Path.Combine(folder, name), "");
            Assert.Equal(2, ActivityFiles.Purge(folder, now));
            Assert.Equal(new[] { old + " best.fit", old + ".txt", recent + ".fit", recent + ".tcx", "my run.fit" }.OrderBy(n => n),
                Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).OrderBy(n => n));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Places_are_all_over_the_map_and_named_once()
    {
        Assert.Equal(Place.All.Count, Place.All.Select(p => p.Name).Distinct().Count());
        Assert.All(Place.All, p => { Assert.InRange(p.At.X, -3500, 4000); Assert.InRange(p.At.Y, -3500, 7000); Assert.InRange(p.At.Z, 1, 800); });
        Assert.True(Place.All.Select(p => p.Area).Distinct().Count() >= 5);
    }
}

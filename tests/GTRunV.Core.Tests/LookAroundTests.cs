using System;
using System.Collections.Generic;
using System.Linq;
using GTRunV.Core;
using Xunit;

public class LookAroundTests
{
    const double Frame = 1 / 60.0;

    [Fact]
    public void Looks_every_way_slowly_and_stays_within_30_degrees()
    {
        var look = new LookAround(new Random(1));
        double side = 0, up = 0, movedAt = 0;
        var moves = new List<double>();
        bool still = true, left = false, right = false, high = false;
        for (double t = 0; t < 3600; t += Frame)
        {
            var next = look.Update(Frame, 350, side, up, false)!.Value;
            double speed = Math.Max(Math.Abs(next.Side - side), Math.Abs(next.Up - up)) / Frame;
            Assert.InRange(speed, 0, 25); // degrees a second
            (side, up) = next;
            Assert.InRange(side, -30.01, 30.01);
            Assert.InRange(up, -0.01, 30.01);
            (left, right, high) = (left || side > 14, right || side < -14, high || up > 14);
            if (still && speed > 0.05) { moves.Add(t - movedAt); movedAt = t; still = false; }
            else if (speed < 0.001) still = true;
        }
        Assert.True(left && right && high);
        Assert.InRange(moves.Count, 85, 125);
        Assert.All(moves, gap => Assert.InRange(gap, 29.5, 40.5));
    }

    [Fact]
    public void Starts_from_the_current_view_and_softens_the_walkers_turns()
    {
        var look = new LookAround(new Random(1));
        var first = look.Update(Frame, 350, 80, -20, false)!.Value;
        Assert.InRange(first.Side, 79, 80);
        Assert.InRange(first.Up, -20, -19);
        for (int i = 0; i < 1200; i++) first = look.Update(Frame, 350, 0, 0, false)!.Value;
        Assert.InRange(first.Side, -0.1, 0.1);
        // The walker turns 90 degrees across north: the camera keeps its view, then follows.
        Assert.InRange(look.Update(Frame, 80, 0, 0, false)!.Value.Side, -90, -89);
        for (int i = 0; i < 500; i++) first = look.Update(Frame, 80, 0, 0, false)!.Value;
        Assert.InRange(first.Side, -1, 1);
    }

    [Fact]
    public void Leaves_the_camera_alone_after_the_user_moves_it()
    {
        var look = new LookAround(new Random(1));
        look.Update(Frame, 0, 0, 0, false);
        Assert.Null(look.Update(Frame, 0, 100, 5, true));
        double t = 0;
        (double Side, double Up)? back;
        while ((back = look.Update(Frame, 0, 100, 5, false)) == null) t += Frame;
        Assert.InRange(t, 29.9, 40.1);
        Assert.InRange(back.Value.Side, 99, 100); // no jump
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using GTRunIV.Core;
using Xunit;

public class LookAroundTests
{
    const double Frame = 1 / 60.0;

    [Fact]
    public void Glances_every_20_seconds_for_5_seconds_and_returns_to_the_front()
    {
        var look = new LookAround(new Random(1));
        double heading = 350, pitch = 0;
        var kinds = new HashSet<string>();
        for (int cycle = 0; cycle < 60; cycle++)
        {
            double held = 0, front = 0;
            for (double t = 0; t < 20; t += Frame)
            {
                var next = look.Update(Frame, 350, heading, pitch, false)!.Value;
                Assert.InRange(Math.Max(Math.Abs(next.Heading - heading), Math.Abs(next.Pitch - pitch)) / Frame, 0, 25); // degrees a second
                (heading, pitch) = next;
                double side = heading - 350;
                Assert.InRange(side, -45.01, 45.01);
                Assert.InRange(pitch, -0.01, 20.01);
                if (Math.Abs(side) > 42 || pitch > 18.7) { held += Frame; kinds.Add(side > 1 ? "left" : side < -1 ? "right" : "up"); }
                if (Math.Abs(side) < 1 && pitch < 1) front += Frame;
            }
            if (cycle == 0) { Assert.Equal(0, held); continue; } // starts by looking ahead
            Assert.InRange(held, 4.5, 6.5);
            Assert.InRange(front, 4, 9);
        }
        Assert.Equal(3, kinds.Count);
    }

    [Fact]
    public void Leaves_the_camera_alone_after_the_user_moves_it()
    {
        var look = new LookAround(new Random(1));
        look.Update(Frame, 0, 0, 0, false);
        Assert.Null(look.Update(Frame, 0, 100, 5, true));
        double t = 0;
        (double Heading, double Pitch)? back;
        while ((back = look.Update(Frame, 0, 100, 5, false)) == null) t += Frame;
        Assert.InRange(t, 19.9, 20.1);
        Assert.InRange(back.Value.Heading, 99, 100); // no jump
    }

    [Fact]
    public void In_first_person_the_user_turns_the_view_and_it_returns_to_the_front()
    {
        var look = new LookAround(new Random(1)) { Hold = 5 };
        double walker = 350, heading = 350, pitch = 0;
        void Run(double seconds) { for (double t = 0; t < seconds; t += Frame) (heading, pitch) = look.Update(Frame, walker, heading, pitch, false)!.Value; }
        Run(1);
        look.Turn(40, 10);
        Run(Frame);
        Assert.InRange(heading, 389, 391); // at once, also past north
        Assert.InRange(pitch, 9, 11);
        Run(4);
        Assert.InRange(heading, 389, 391); // stays
        walker = 20;
        look.Turn(1, 0);
        Run(4.5);
        Assert.InRange(Angle.Difference(heading, walker), 38, 42); // turns along with the walker
        look.Turn(1000, -1000);
        Run(Frame);
        Assert.InRange(Angle.Difference(heading, walker), 105, 111); // not into the character's own head
        Assert.InRange(pitch, -61, -58);
        Run(12);
        Assert.InRange(Angle.Difference(heading, walker), -1, 1);
        Assert.InRange(pitch, -1, 1);
    }

    [Fact]
    public void First_person_does_not_wait_after_the_user_had_the_camera()
    {
        var look = new LookAround(new Random(1));
        look.Update(Frame, 0, 0, 0, true);
        Assert.Null(look.Update(Frame, 0, 0, 0, false));
        look.Turn(0, 0); // called every frame
        Assert.NotNull(look.Update(Frame, 0, 0, 0, false));
    }

    [Fact]
    public void Glances_after_one_wait_not_two_once_the_user_lets_go()
    {
        var look = new LookAround(new Random(1));
        look.Update(Frame, 0, 0, 0, true);
        double heading = 0, pitch = 0;
        for (double t = 0; t < 20 + LookAround.TurnSeconds; t += Frame)
            if (look.Update(Frame, 0, heading, pitch, false) is { } next) (heading, pitch) = next;
        Assert.True(Math.Abs(heading) > 40 || pitch > 17);
    }

    [Fact]
    public void Camera_turns_smoothly_when_the_walker_jerks_round()
    {
        var look = new LookAround(new Random(1));
        double walker = 0, camera = 0, speed = 0;
        for (int i = 0; i < 900; i++)
        {
            if (i is > 100 and < 160) walker += i % 7 == 0 ? 9 : -0.5; // uneven, and past north
            double next = look.Update(Frame, walker % 360, camera, 0, false)!.Value.Heading;
            double nextSpeed = (next - camera) / Frame;
            Assert.InRange(Math.Abs(nextSpeed - speed), 0, 2); // degrees a second, per frame
            (camera, speed) = (next, nextSpeed);
        }
        Assert.Equal(walker, camera, 0);
    }
}

public class SightTests
{
    const double Frame = 1 / 60.0;

    static LookAround Looking(int seed, params Sight[] sights) => new(new Random(seed)) { Sights = sights, Every = 20, Hold = 5, SideAngle = 30, UpAngle = 20 };

    static Dictionary<string, int> Count(LookAround look, int glances)
    {
        var counts = new Dictionary<string, int> { ["none"] = 0 };
        Sight? before = null;
        for (double t = 0; t < glances * 20; t += Frame)
        {
            look.Update(Frame, 0, 0, 0, false);
            if (look.Target != null && look.Target != before) counts[look.Target.Name] = (counts.TryGetValue(look.Target.Name, out int n) ? n : 0) + 1;
            before = look.Target;
        }
        return counts;
    }

    [Fact]
    public void Looks_at_the_sights_in_view_more_often_but_not_always()
    {
        var look = Looking(1,
            new Sight("near left", -60, 80, 30, 1000, 20, 3), new Sight("near right", 80, 60, 30, 1000, 20, 2),
            new Sight("behind", 0, -100, 30, 1000, 20, 3), new Sight("too far", -2000, 2000, 30, 1000, 20, 3), new Sight("hidden", -80, 80, 30, 1000, 20, 3));
        look.InView = s => s.Name != "hidden";
        var counts = Count(look, 200);
        Assert.DoesNotContain("behind", counts.Keys);
        Assert.DoesNotContain("too far", counts.Keys);
        Assert.DoesNotContain("hidden", counts.Keys);
        int both = counts["near left"] + counts["near right"];
        Assert.True(counts["near left"] > 20 && counts["near right"] > 20);
        Assert.InRange(both, 60, 180);
    }

    [Fact]
    public void Keeps_the_camera_on_a_sight_while_walking_by()
    {
        var tower = new Sight("tower", -50, 60, 20, 1000, 20, 1000); // so appealing that it is always chosen
        var look = Looking(1, tower);
        double y = 0, heading = 0, closest = 180;
        for (double t = 0; t < 29; t += Frame, y += 1.5 * Frame)
        {
            look.Eye = (0, y, 0);
            heading = look.Update(Frame, 0, 0, 0, false)!.Value.Heading;
            double bearing = Math.Atan2(50, 60 - y) * 180 / Math.PI;
            if (look.Target == tower) closest = Math.Min(closest, Math.Abs(bearing - heading));
        }
        Assert.InRange(closest, 0, 3);
    }

    [Fact]
    public void Looks_ahead_while_turning_a_corner()
    {
        var look = Looking(1);
        double walker = 0, heading = 0;
        for (double t = 0; t < 23.5; t += Frame) heading = look.Update(Frame, walker, 0, 0, false)!.Value.Heading;
        // A quarter turn within a second, in the middle of a glance.
        for (double t = 0; t < 8; t += Frame)
        {
            walker = Math.Min(90, walker + 90 * Frame);
            heading = look.Update(Frame, walker, 0, 0, false)!.Value.Heading;
        }
        Assert.Equal(90, heading, 0);
    }

    [Fact]
    public void Sights_are_plausible_and_named_once()
    {
        Assert.Equal(Sight.All.Count, Sight.All.Select(s => s.Name).Distinct().Count());
        Assert.All(Sight.All, s => { Assert.InRange(s.X, -2400, 3000); Assert.InRange(s.Y, -1200, 2300); Assert.InRange(s.Z, 1, 400); Assert.True(s.Range > s.Radius); });
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using GTRunV.Core;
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

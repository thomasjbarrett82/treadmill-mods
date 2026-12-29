using System;
using System.Collections.Generic;
using System.Linq;

namespace GTRunV.Core;

/// Decides where the camera looks while the autopilot walks: ahead, with a slow glance to the
/// left, to the right, up or at a sight now and then, as a walker would look around. Angles are in degrees.
public sealed class LookAround
{
    const double GlideSeconds = 1.6;
    /// About how long a turn takes.
    public const double TurnSeconds = 4;
    /// Sights may be further to the side than an ordinary glance, but not over the shoulder.
    const double SightSide = 70, SightUp = 35;
    const double Turning = 15, Steady = 8;

    readonly Random random;
    readonly Queue<Sight> seen = new();
    double time, side, up;
    bool glancing;
    double heading, headingSpeed, pitch, pitchSpeed;
    double body, bodySpeed; // the walker's heading, smoothed: far from the real one = turning a corner
    bool running, yielded;

    public LookAround(Random random) => this.random = random;

    public double Every { get; set; } = 20;
    public double Hold { get; set; } = 5;
    public double SideAngle { get; set; } = 45;
    public double UpAngle { get; set; } = 20;

    /// What there is to see, or none. The walker's eyes are at Eye.
    public IReadOnlyList<Sight> Sights { get; set; } = Array.Empty<Sight>();
    public (double X, double Y, double Z) Eye { get; set; }
    /// Whether nothing blocks the view. Asked only when a glance begins.
    public Func<Sight, bool> InView { get; set; } = _ => true;
    /// The sight being looked at.
    public Sight? Target { get; private set; }

    /// Call every frame with the walker's compass heading and the camera's compass heading and
    /// pitch. Returns where to point the camera, or null to leave it alone.
    public (double Heading, double Pitch)? Update(double elapsed, double walker, double cameraHeading, double cameraPitch, bool userIsLooking)
    {
        if (userIsLooking) (yielded, running, time, Target) = (true, false, 0, null);
        time += elapsed;
        if (yielded && time < Every) return null;
        if (!running)
        {
            // Start from wherever the camera is, so that it never jumps.
            (heading, headingSpeed, pitch, pitchSpeed, body, bodySpeed) = (cameraHeading, 0, cameraPitch, 0, walker, 0);
            // After the user's turn the wait is already over, so glance at once.
            (running, yielded, time) = (true, false, yielded ? Every : 0);
            LookAhead();
        }
        Glide(ref body, ref bodySpeed, body + Angle.Difference(walker, body), elapsed);
        double turning = Math.Abs(Angle.Difference(walker, body));

        // Glancing and turning a corner at once is too much movement: the corner comes first.
        if (!glancing && time >= Every && turning < Steady) Glance(walker);
        else if (glancing && (time >= TurnSeconds + Hold || turning > Turning)) LookAhead(); // time runs on: Every is from glance to glance

        if (Target != null)
        {
            // Keep looking at it while walking by, until it is too far behind.
            var (toSide, toUp) = Direction(Target, walker);
            if (Math.Abs(toSide) > SightSide + 20) LookAhead();
            else (side, up) = (toSide, toUp);
        }

        // Following the compass heading smoothly also softens the walker's own turns.
        Glide(ref heading, ref headingSpeed, heading + Angle.Difference(walker + side, heading), elapsed);
        Glide(ref pitch, ref pitchSpeed, up, elapsed);
        return (heading, pitch);
    }

    /// Forget everything: the autopilot has stopped.
    public void Stop() => (running, yielded, Target) = (false, false, null);

    void LookAhead() => (glancing, side, up, Target) = (false, 0, 0, null);

    void Glance(double walker)
    {
        (glancing, time) = (true, 0);
        // An ordinary glance weighs 1. The more there is to see, the more often it is a sight.
        var choices = Sights.Select(s => (Sight: s, Weight: Weight(s, walker))).Where(c => c.Weight > 0 && InView(c.Sight)).ToList();
        double pick = random.NextDouble() * (1 + choices.Sum(c => c.Weight)) - 1;
        if (pick >= 0)
            foreach (var (sight, weight) in choices)
            {
                if ((pick -= weight) >= 0) continue;
                Target = sight;
                seen.Enqueue(sight);
                if (seen.Count > 3) seen.Dequeue();
                return;
            }
        int way = random.Next(3);
        (side, up) = way == 0 ? (SideAngle, 0d) : way == 1 ? (-SideAngle, 0d) : (0d, UpAngle);
    }

    double Weight(Sight s, double walker)
    {
        double distance = s.DistanceTo(Eye.X, Eye.Y);
        if (distance >= s.Range || distance < 15) return 0;
        var (toSide, toUp) = Direction(s, walker);
        if (Math.Abs(toSide) > SightSide || (Math.Abs(toSide) < 10 && toUp < 10)) return 0; // out of reach, or already ahead
        return s.Appeal * (1 - 0.7 * distance / s.Range) * (seen.Contains(s) ? 0.15 : 1);
    }

    (double Side, double Up) Direction(Sight s, double walker)
    {
        double bearing = Math.Atan2(-(s.X - Eye.X), s.Y - Eye.Y) * 180 / Math.PI;
        double rise = Math.Atan2(s.Z - Eye.Z, Math.Max(s.DistanceTo(Eye.X, Eye.Y), 1)) * 180 / Math.PI;
        return (Angle.Difference(bearing, walker), Math.Max(-15, Math.Min(SightUp, rise)));
    }

    /// A critically damped spring: starts and stops gently, never overshoots.
    static void Glide(ref double value, ref double speed, double goal, double elapsed)
    {
        double w = 2 / GlideSeconds, offset = value - goal, fade = Math.Exp(-w * elapsed);
        double push = (speed + w * offset) * elapsed;
        speed = (speed - w * push) * fade;
        value = goal + (offset + push) * fade;
    }
}

/// The game's first-person camera is aimed relative to the character, who turns a little more before
/// the picture is drawn, so the view shakes in every turn. This measures by how much, and says how
/// much of the next turn to allow for in advance.
public sealed class TurnLag
{
    double both, square = 4; // begins by allowing for nothing
    double asked, allowed, turn, walker;
    bool started;

    /// How many frames' worth of turning go by before the picture is drawn.
    public double Frames => Math.Max(0, Math.Min(2, both / square));
    /// How far off the last picture was, in degrees.
    public double Error { get; private set; }

    /// walker and shown: the headings of the character and of the last picture. aim: the wanted one.
    /// Returns the heading to ask for, relative to the character.
    public double Update(double walker, double shown, double aim)
    {
        double turned = started ? Angle.Difference(walker, this.walker) : 0;
        Error = started ? Angle.Difference(shown, asked) : 0;
        double missed = Error + allowed;
        if (started && Math.Abs(turn) is > 0.1 and < 20 && Math.Abs(missed) < 20)
        {
            both = both * 0.99 + missed * turn;
            square = square * 0.99 + turn * turn;
        }
        turn = Math.Abs(turned) < 20 ? turned : 0; // more is a jump, not a turn
        (this.walker, asked, allowed, started) = (walker, aim, Frames * turn, true);
        return Angle.Difference(aim - allowed, walker);
    }

    /// The camera was aimed by someone else in between.
    public void Pause() => started = false;
}

public static class Angle
{
    /// From b to a the short way round, from -180 to 180.
    public static double Difference(double a, double b) => ((a - b) % 360 + 540) % 360 - 180;
}

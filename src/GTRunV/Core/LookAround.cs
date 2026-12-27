using System;

namespace GTRunV.Core;

/// Decides where the camera looks while the autopilot walks: every 30 to 40 seconds it turns
/// slowly to the left, to the right, up or straight ahead, as a walker would look around.
public sealed class LookAround
{
    public const double MaxAngle = 30, MinWait = 30, MaxWait = 40;
    const double GlideSeconds = 2; // a turn takes about three times this
    static readonly string[] Directions = { "ahead", "left", "right", "up" };

    readonly Random random;
    string direction = "ahead";
    double wait, targetSide, targetUp;
    double heading, headingSpeed, pitch, pitchSpeed;
    bool running, yielded;

    public LookAround(Random random) => this.random = random;

    /// Call every frame, with the walker's compass heading and where the camera is now relative to
    /// it, in degrees (left and up are positive). Returns where to put the camera, or null to leave it alone.
    public (double Side, double Up)? Update(double elapsed, double walker, double side, double up, bool userIsLooking)
    {
        if (userIsLooking) (yielded, running, wait) = (true, false, NextWait());
        wait -= elapsed;
        if (yielded && wait > 0) return null;
        if (!running)
        {
            // Start from wherever the camera is, so that it never jumps.
            (heading, headingSpeed, pitch, pitchSpeed) = (walker + side, 0, up, 0);
            if (!yielded) wait = NextWait();
            (running, yielded) = (true, false);
        }
        if (wait <= 0)
        {
            Choose();
            wait = NextWait();
        }
        // Following the compass heading smoothly also softens the walker's own turns.
        double goal = heading + Difference(walker + targetSide, heading);
        Glide(ref heading, ref headingSpeed, goal, elapsed);
        Glide(ref pitch, ref pitchSpeed, targetUp, elapsed);
        return (Difference(heading, walker), pitch);
    }

    /// Forget everything: the autopilot has stopped, or the user has the camera.
    public void Stop() => (running, yielded, direction, targetSide, targetUp) = (false, false, "ahead", 0, 0);

    void Choose()
    {
        string next;
        do next = Directions[random.Next(Directions.Length)]; while (next == direction);
        direction = next;
        double angle = MaxAngle * (0.5 + random.NextDouble() / 2);
        targetSide = next == "left" ? angle : next == "right" ? -angle : 0;
        targetUp = next == "up" ? angle : 0;
    }

    double NextWait() => MinWait + random.NextDouble() * (MaxWait - MinWait);

    /// From b to a the short way round, from -180 to 180.
    static double Difference(double a, double b) => ((a - b) % 360 + 540) % 360 - 180;

    /// A critically damped spring: starts and stops gently, never overshoots.
    static void Glide(ref double value, ref double speed, double goal, double elapsed)
    {
        double w = 2 / GlideSeconds, offset = value - goal, fade = Math.Exp(-w * elapsed);
        double push = (speed + w * offset) * elapsed;
        speed = (speed - w * push) * fade;
        value = goal + (offset + push) * fade;
    }
}

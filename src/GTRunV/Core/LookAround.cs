using System;

namespace GTRunV.Core;

/// Decides where the camera looks while the autopilot walks: ahead, with a slow glance to the
/// left, to the right or up now and then, as a walker would look around. Angles are in degrees.
public sealed class LookAround
{
    const double GlideSeconds = 1.6;
    /// About how long a turn takes.
    public const double TurnSeconds = 4;

    readonly Random random;
    double time, side, up;
    bool glancing;
    double heading, headingSpeed, pitch, pitchSpeed;
    bool running, yielded;

    public LookAround(Random random) => this.random = random;

    public double Every { get; set; } = 20;
    public double Hold { get; set; } = 5;
    public double SideAngle { get; set; } = 45;
    public double UpAngle { get; set; } = 20;

    /// Call every frame with the walker's compass heading and the camera's compass heading and
    /// pitch. Returns where to point the camera, or null to leave it alone.
    public (double Heading, double Pitch)? Update(double elapsed, double walker, double cameraHeading, double cameraPitch, bool userIsLooking)
    {
        if (userIsLooking) (yielded, running, time) = (true, false, 0);
        time += elapsed;
        if (yielded && time < Every) return null;
        if (!running)
        {
            // Start from wherever the camera is, so that it never jumps.
            (heading, headingSpeed, pitch, pitchSpeed) = (cameraHeading, 0, cameraPitch, 0);
            // After the user's turn the wait is already over, so glance at once.
            (running, yielded, glancing, side, up, time) = (true, false, false, 0, 0, yielded ? Every : 0);
        }
        if (!glancing && time >= Every)
        {
            (glancing, time) = (true, 0);
            int way = random.Next(3);
            (side, up) = way == 0 ? (SideAngle, 0d) : way == 1 ? (-SideAngle, 0d) : (0d, UpAngle);
        }
        else if (glancing && time >= TurnSeconds + Hold) (glancing, side, up) = (false, 0, 0); // time runs on: Every is from glance to glance

        // Following the compass heading smoothly also softens the walker's own turns.
        Glide(ref heading, ref headingSpeed, heading + Angle.Difference(walker + side, heading), elapsed);
        Glide(ref pitch, ref pitchSpeed, up, elapsed);
        return (heading, pitch);
    }

    /// Forget everything: the autopilot has stopped.
    public void Stop() => (running, yielded) = (false, false);

    /// A critically damped spring: starts and stops gently, never overshoots.
    static void Glide(ref double value, ref double speed, double goal, double elapsed)
    {
        double w = 2 / GlideSeconds, offset = value - goal, fade = Math.Exp(-w * elapsed);
        double push = (speed + w * offset) * elapsed;
        speed = (speed - w * push) * fade;
        value = goal + (offset + push) * fade;
    }
}

public static class Angle
{
    /// From b to a the short way round, from -180 to 180.
    public static double Difference(double a, double b) => ((a - b) % 360 + 540) % 360 - 180;
}

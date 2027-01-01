using System;

namespace RedDeadRun2.Core;

public enum Gait { Stopped, Walk, Jog, Sprint }

/// Chooses how the character should move for a given belt speed.
public sealed class PaceSelector
{
    public const double MphPerMps = 1 / 0.44704;

    // The console moves in 0.1 mph steps, so switch halfway, with hysteresis much smaller than a step.
    const double SprintFrom = 7.95, Hysteresis = 0.02;

    /// The character's own speeds, as the speed test measures them. Until then, a guess.
    public SpeedCurve Curve = SpeedCurve.Guess;

    /// The user's definition: walk up to the speed of the game's own full walk (3.1 mph), unlike in the other mods, and sprint from 8.0 as in those.
    /// This is halfway between the first of the console's steps that is at least as fast as that walk, and the next.
    double JogFrom => Math.Ceiling(Math.Round(Curve.Mph(1) * 10, 3)) / 10 + 0.05;

    public Gait Gait { get; private set; }

    /// The game's number for how to move: 1 = walk, 2 = run, 3 = sprint, and all between.
    public float Blend { get; private set; }

    /// The character's speed in the game in metres per second.
    public double GameMps => Gait == Gait.Stopped ? 0 : Curve.Mph(Blend) / MphPerMps;

    public void Update(double beltMph)
    {
        if (beltMph <= 0) { Gait = Gait.Stopped; Blend = 0; return; }

        bool sprint = beltMph >= SprintFrom - (Gait == Gait.Sprint ? Hysteresis : 0);
        bool jog = beltMph >= JogFrom - (Gait >= Gait.Jog ? Hysteresis : 0);
        Gait = sprint ? Gait.Sprint : jog ? Gait.Jog : Gait.Walk;
        double wanted = Math.Max(beltMph, Lively(beltMph, Gait) * Curve.Mph((int)Gait));
        Blend = (float)Curve.Blend(wanted, Gait == Gait.Walk);
    }

    /// For the speed test.
    public void Hold(float blend) => (Gait, Blend) = (blend <= 1 ? Gait.Walk : blend <= 2 ? Gait.Jog : Gait.Sprint, blend);

    /// The slowest part of a gait's own speed to use. Jogging and sprinting are faster in the game than on the belt, because at true
    /// speed they look like slow motion. The proportions are those chosen by the user for GTA V. Walking matches the belt.
    static double Lively(double belt, Gait gait) => gait switch
    {
        Gait.Jog => 0.70 + (belt - 4.1) * (0.90 - 0.70) / (7.9 - 4.1),
        Gait.Sprint => Math.Min(1, 0.80 + (belt - 8.0) * (1.00 - 0.80) / (12.0 - 8.0)),
        _ => 0,
    };
}

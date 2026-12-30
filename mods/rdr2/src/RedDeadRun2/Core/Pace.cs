using System;

namespace RedDeadRun2.Core;

public enum Gait { Stopped, Walk, Jog, Sprint }

/// Chooses how the character should move for a given belt speed.
public sealed class PaceSelector
{
    public const double MphPerMps = 1 / 0.44704;

    // The user's definition: walk up to 4.0 mph, jog from 4.1, sprint from 8.0. The console
    // moves in 0.1 mph steps, so switch halfway, with hysteresis much smaller than a step.
    const double JogFrom = 4.05, SprintFrom = 7.95, Hysteresis = 0.02;

    /// The game does not play the animations faster than this.
    public const double FastestRate = 1.15;

    /// The character's own speed for each gait in mph, as the speed test measures it. Until then, guesses.
    public double WalkMph = 3.4, JogMph = 7.8, SprintMph = 12.5;

    public Gait Gait { get; private set; }

    /// Animation rate for SET_PED_MOVE_RATE_OVERRIDE.
    public float Rate { get; private set; } = 1f;

    /// The game's number for the gait in movement tasks: 1 = walk, 2 = run, 3 = sprint.
    public float Blend => (int)Gait;

    /// The character's speed in the game in metres per second.
    public double GameMps => Gait == Gait.Stopped ? 0 : Natural * Rate / MphPerMps;

    double Natural => Gait == Gait.Walk ? WalkMph : Gait == Gait.Jog ? JogMph : SprintMph;

    public void Update(double beltMph)
    {
        if (beltMph <= 0) { Gait = Gait.Stopped; Rate = 1f; return; }

        bool sprint = beltMph >= SprintFrom - (Gait == Gait.Sprint ? Hysteresis : 0);
        bool jog = beltMph >= JogFrom - (Gait >= Gait.Jog ? Hysteresis : 0);
        Gait = sprint ? Gait.Sprint : jog ? Gait.Jog : Gait.Walk;
        Rate = (float)Math.Max(0.1, Math.Min(FastestRate, Math.Max(Lively(beltMph, Gait), beltMph / Natural)));
    }

    /// For the speed test.
    public void Hold(Gait gait, float rate) => (Gait, Rate) = (gait, rate);

    /// The slowest that an animation may play. Jogging and sprinting are faster in the game than on the belt, because at true
    /// speed they play in slow motion. The proportions are those chosen by the user for GTA V. Walking matches the belt.
    static double Lively(double belt, Gait gait) => gait switch
    {
        Gait.Jog => 0.70 + (belt - 4.1) * (0.90 - 0.70) / (7.9 - 4.1),
        Gait.Sprint => 0.80 + (belt - 8.0) * (1.00 - 0.80) / (12.0 - 8.0),
        _ => 0,
    };
}

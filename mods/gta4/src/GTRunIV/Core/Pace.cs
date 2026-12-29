using System;

namespace GTRunIV.Core;

public enum Gait { Stopped, Walk, Jog, Sprint }

/// Chooses how the character should move for a given belt speed.
public sealed class PaceSelector
{
    public const double MphPerMps = 1 / 0.44704;

    // The user's definition: walk up to 4.0 mph, jog from 4.1, sprint from 8.0. The console
    // moves in 0.1 mph steps, so switch halfway, with hysteresis much smaller than a step.
    const double JogFrom = 4.05, SprintFrom = 7.95, Hysteresis = 0.02;

    /// The game's own speed for each gait in mph, as the speed test measures it.
    public double WalkMph = 3.89, JogMph = 10.61, SprintMph = 15.78;

    public Gait Gait { get; private set; }

    /// Animation rate for SET_CHAR_MOVE_ANIM_SPEED_MULTIPLIER.
    public float Rate { get; private set; } = 1f;

    /// The game's number for the gait in movement tasks.
    public int MoveState => (int)Gait + 1;

    /// The character's speed in the game in metres per second.
    public double GameMps => Gait == Gait.Stopped ? 0 : Natural * Rate / MphPerMps;

    double Natural => Gait == Gait.Walk ? WalkMph : Gait == Gait.Jog ? JogMph : SprintMph;

    public void Update(double beltMph)
    {
        if (beltMph <= 0) { Gait = Gait.Stopped; Rate = 1f; return; }

        bool sprint = beltMph >= SprintFrom - (Gait == Gait.Sprint ? Hysteresis : 0);
        bool jog = beltMph >= JogFrom - (Gait >= Gait.Jog ? Hysteresis : 0);
        Gait = sprint ? Gait.Sprint : jog ? Gait.Jog : Gait.Walk;
        Rate = (float)Math.Max(0.1, Math.Min(2, GameMph(beltMph, Gait) / Natural));
    }

    /// For the speed test.
    public void Hold(Gait gait, float rate) => (Gait, Rate) = (gait, rate);

    /// "Lively" speeds, chosen by the user for GTA V: walking matches the belt, but jogging and sprinting
    /// are faster in the game, because at true speed those animations play in slow motion.
    static double GameMph(double belt, Gait gait) => gait switch
    {
        Gait.Jog => 7.4 + (belt - 4.1) * (9.5 - 7.4) / (7.9 - 4.1),
        Gait.Sprint => 12.7 + (belt - 8.0) * (15.8 - 12.7) / (12.0 - 8.0),
        _ => belt,
    };
}

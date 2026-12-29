using System;
using GTA;
using GTA.Native;
using GTRunIV.Core;

namespace GTRunIV;

/// The game's functions that ScriptHookDotNet does not wrap, or wraps differently from what we need.
static class Natives
{
    public static Player Player => Game.LocalPlayer;
    public static Ped Me => Game.LocalPlayer.Character;

    public static float Flat(Vector3 a, Vector3 b) => a.DistanceTo2D(b);
    public static Vector3 V(Point p) => new(p.X, p.Y, p.Z);

    /// The direction of a compass heading, on the level.
    public static Vector3 Direction(double heading)
    {
        double h = heading * Math.PI / 180;
        return new Vector3((float)-Math.Sin(h), (float)Math.Cos(h), 0);
    }

    public static float Heading(Vector3 direction) => (float)(Math.Atan2(-direction.X, direction.Y) * 180 / Math.PI);

    /// Looks for ground from the given height above the point down.
    public static bool Ground(Vector3 at, float from, out float z)
    {
        Pointer found = new(typeof(float));
        Function.Call("GET_GROUND_Z_FOR_3D_COORD", at.X, at.Y, at.Z + from, found);
        z = found;
        return z != 0 && z < at.Z + from; // it answers 0 if there is none
    }

    public static Vector3 OnGround(Vector3 at, float from) => Ground(at, from, out float z) ? new Vector3(at.X, at.Y, z) : at;

    /// The nearest place to stand, which can be far away.
    public static bool SafePosition(Vector3 near, bool pavement, out Vector3 found)
    {
        Pointer x = new(typeof(float)), y = new(typeof(float)), z = new(typeof(float));
        bool any = Function.Call<bool>("GET_SAFE_POSITION_FOR_CHAR", near.X, near.Y, near.Z, pavement, x, y, z);
        found = new Vector3(x, y, z);
        return any && (found.X != 0 || found.Y != 0);
    }

    /// 1 = Broker, Dukes and Bohan, 2 = Algonquin, 3 = Alderney.
    public static int Island(double x, double y) => Function.Call<int>("GET_MAP_AREA_FROM_COORDS", (float)x, (float)y, 10f);
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using RDR2.Math;
using RDR2.Native;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// A position as the game writes it: 8 bytes for each number, 24 in all. The hook's own Vector3 has 4 for each, so it must not be used
/// where the game fills in a position: Y would be 0, Z would be Y, and the memory after it is overwritten.
[StructLayout(LayoutKind.Explicit, Size = 24)]
struct GameVector
{
    [FieldOffset(0)] public float X;
    [FieldOffset(8)] public float Y;
    [FieldOffset(16)] public float Z;

    public readonly Vector3 Value => new(X, Y, Z);
}

/// The game's functions in the shape that the mod needs.
static unsafe class Natives
{
    /// What a line of sight stops at: the ground, buildings and rocks, and objects.
    const int MapAndObjects = 1 | 16;

    static readonly Dictionary<string, uint> hashes = new();

    public static int Player => PLAYER.PLAYER_ID();
    public static int Me => PLAYER.PLAYER_PED_ID();
    public static bool Playing => ENTITY.DOES_ENTITY_EXIST(Me) && PLAYER.IS_PLAYER_PLAYING(Player);
    public static Vector3 Position(int entity) => ENTITY.GET_ENTITY_COORDS(entity, true, true);
    public static float Facing(int entity) => ENTITY.GET_ENTITY_HEADING(entity);
    public static float FrameTime => MISC.GET_FRAME_TIME();

    /// The game's number for a name (Jenkins one-at-a-time).
    public static uint Hash(string name)
    {
        if (hashes.TryGetValue(name, out uint known)) return known;
        uint hash = 0;
        foreach (byte b in Encoding.ASCII.GetBytes(name.ToLowerInvariant()))
        {
            hash += b;
            hash += hash << 10;
            hash ^= hash >> 6;
        }
        hash += hash << 3;
        hash ^= hash >> 11;
        hash += hash << 15;
        return hashes[name] = hash;
    }

    public static float Flat(Vector3 a, Vector3 b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    public static Vector3 V(Point p) => new(p.X, p.Y, p.Z);

    /// The same direction on the level, one metre long, or zero.
    public static Vector3 Level(Vector3 v)
    {
        float length = (float)Math.Sqrt(v.X * v.X + v.Y * v.Y);
        return length < 0.01f ? new Vector3(0, 0, 0) : new Vector3(v.X / length, v.Y / length, 0);
    }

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
        float found = 0;
        bool any = MISC.GET_GROUND_Z_FOR_3D_COORD(at.X, at.Y, at.Z + from, &found, false);
        z = found;
        return any && z < at.Z + from;
    }

    public static Vector3 OnGround(Vector3 at, float from) =>
        Ground(at, from, out float z) && Math.Abs(z - at.Z) < 50 ? new Vector3(at.X, at.Y, z) : at;

    /// What the ground is made of, looking from the given height above the point down, or null if there is none.
    public static uint? Material(Vector3 at, float from)
    {
        long z = 0, material = 0, flags = 0;
        // By number: the game writes four bytes for each, into eight to be safe. 17: the map and objects, as the game's own scripts ask.
        int any = Function.Call<int>(0xBBE5B63EFFB08E68, at.X, at.Y, at.Z + from, 17, (float*)&z, (int*)&material, (int*)&flags);
        return any != 0 ? (uint)material : null;
    }

    /// The nearest place to stand, which can be far away.
    public static bool SafePosition(Vector3 near, out Vector3 found)
    {
        GameVector at = default;
        bool any = PATHFIND.GET_SAFE_COORD_FOR_PED(near.X, near.Y, near.Z, false, (Vector3*)&at, 0);
        found = at.Value;
        return any && (at.X != 0 || at.Y != 0);
    }

    /// Where something is in the way between two points, or null.
    public static Vector3? Hit(Vector3 from, Vector3 to, int ignore)
    {
        int test = SHAPETEST.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE(from.X, from.Y, from.Z, to.X, to.Y, to.Z, MapAndObjects, ignore, 7);
        // By number: the hook declares hit as one byte, and the game writes four.
        long hit = 0, entity = 0;
        GameVector at = default, normal = default;
        int result = Function.Call<int>(0xEDE8AC7C5108FB1D, test, (int*)&hit, (Vector3*)&at, (Vector3*)&normal, (int*)&entity);
        return result == 2 && (int)hit != 0 ? at.Value : null;
    }

    /// The text in the form that the game's text functions take. It is a pointer, so it goes on as a number.
    public static InputArgument Literal(string text) =>
        new(Function.Call<ulong>(0xFA925AC00EB830B9, 10, "LITERAL_STRING", text.Replace('~', '-')));

    /// The game stops obeying a control for this frame.
    public static void Disable(RDR2.eInputType control) => PAD.DISABLE_CONTROL_ACTION(0, (uint)control, false);
}

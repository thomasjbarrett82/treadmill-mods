using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GTRunV;

/// Stops screensavers (Steam Big Picture, Windows) from starting during a long walk, by faking a
/// little input: F15, a key no keyboard or game uses, and a mouse nudge of one pixel and back.
public sealed class KeepAwake
{
    const double EverySeconds = 50;
    readonly Stopwatch since = Stopwatch.StartNew();

    /// The nudge may still show up as camera movement.
    public bool JustNudged => since.Elapsed.TotalSeconds < 0.3;

    /// Call every frame while there is no input because the treadmill is doing the walking.
    public void Update()
    {
        if (since.Elapsed.TotalSeconds < EverySeconds) return;
        since.Restart();
        const uint systemRequired = 1, displayRequired = 2;
        SetThreadExecutionState(systemRequired | displayRequired);
        const ushort f15 = 0x7E;
        const uint keyUp = 2, move = 1;
        var inputs = new[]
        {
            new Input { Type = 1, Key = new KeyInput { Key = f15 } },
            new Input { Type = 1, Key = new KeyInput { Key = f15, Flags = keyUp } },
            new Input { Type = 0, Mouse = new MouseInput { X = 1, Flags = move } },
            new Input { Type = 0, Mouse = new MouseInput { X = -1, Flags = move } },
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Explicit)] // the 64-bit layout; the game is 64-bit
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public MouseInput Mouse;
        [FieldOffset(8)] public KeyInput Key;
    }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
}

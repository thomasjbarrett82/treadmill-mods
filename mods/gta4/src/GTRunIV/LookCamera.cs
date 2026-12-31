using System;
using System.Diagnostics;
using System.IO;
using GTA;
using GTA.Native;
using GTRunIV.Core;

namespace GTRunIV;

/// The camera while looking around on autopilot. The game's own camera can only be aimed relative
/// to the character, so it jerks whenever the character turns. This one follows the character's
/// position but is aimed by the compass.
public sealed class LookCamera
{
    const int BlendMs = 900;
    const double DegreesPerStep = 0.08, StickDegreesPerSecond = 120;
    const float BeforeHead = 0.45f, EyesAboveHead = 0.08f; // the head's position is that of its joint

    readonly ModSettings settings;
    readonly LookAround look = new(new Random());
    readonly Stopwatch sinceHandover = Stopwatch.StartNew(), sinceTakeover = new(), sinceUser = Stopwatch.StartNew(), sinceSample = Stopwatch.StartNew();
    Camera? camera;
    Ped? walker;
    bool rendering, used, failed;
    string logged = "";
    bool writing;
    double heading, pitch;
    float distance, height, lean, headHeight;
    bool cut; // to and from first person: a glide would go through the head
    Vector3 placed; // where the camera should be

    public LookCamera(ModSettings settings) => this.settings = settings;

    /// The way the game's own camera points.
    public static Vector3 GameCamera => Game.DefaultCamera.Rotation;

    /// Call every frame in which the autopilot steers, and only then: without autopilot the
    /// normal camera sets the direction.
    public void Update()
    {
        var me = Natives.Me;
        if (!settings.LookAround || failed || (rendering && walker != me)) return;
        used = true;
        var (right, down) = UserInput();
        bool userIsLooking = false;
        if (FirstPerson) look.Turn(-right, settings.LookInvert ? down : -down);
        else
        {
            if (right != 0 || down != 0) sinceUser.Restart();
            userIsLooking = sinceUser.ElapsedMilliseconds < 100;
        }
        if (userIsLooking) Log("user has the camera");
        (look.Every, look.Hold, look.SideAngle, look.UpAngle) = (settings.LookEvery, settings.LookHold, settings.LookSideAngle, settings.LookUpAngle);

        var eye = me.Position + new Vector3(0, 0, 0.7f);
        look.Eye = (eye.X, eye.Y, eye.Z);
        // Whether a building is in the way is not known: the game has no function for it.
        look.Sights = settings.LookAtSights ? Sight.All : Array.Empty<Sight>();
        var normal = GameCamera;
        // First person begins looking ahead, the rest from where the normal camera is.
        var next = look.Update(Game.LastFrameTime, me.Heading, rendering ? heading : FirstPerson ? me.Heading : normal.Z, rendering ? pitch : FirstPerson ? 0 : normal.X, userIsLooking);
        if (next is not { } aim)
        {
            HandBack(true);
            return;
        }
        (heading, pitch) = aim;
        if (!rendering) TakeOver(me);
        else if (camera == null || !camera.Exists() || (sinceTakeover.ElapsedMilliseconds > BlendMs && camera.Position.DistanceTo(placed) > 5))
        {
            failed = true;
            Log((camera != null && camera.Exists() ? $"our camera is at {camera.Position} instead of {placed}" : "our camera is gone") + ": not looking around");
            Stop();
            return;
        }
        if (!rendering || (sinceTakeover.ElapsedMilliseconds > BlendMs + 1000 && !camera!.isActive))
        {
            failed = true;
            Log("the game did not show our camera: not looking around");
            Stop();
            return;
        }
        Log("looking around" + (look.Target is { } sight ? " at " + sight.Name : ""));
        Place(me);
        Sample(me);
    }

    /// How far the user turns the view in this frame, in degrees, with the mouse or the right stick. Tiny movements do not
    /// count, except in first person, where they do not take the camera away.
    (double Right, double Down) UserInput()
    {
        Pointer x = new(typeof(int)), y = new(typeof(int));
        Function.Call("GET_MOUSE_INPUT", x, y);
        int still = FirstPerson ? 0 : 2;
        if (Math.Abs((int)x) > still || Math.Abs((int)y) > still) return ((int)x * DegreesPerStep * settings.LookMouseSpeed, (int)y * DegreesPerStep * settings.LookMouseSpeed);
        if (!Function.Call<bool>("IS_USING_CONTROLLER")) return default;
        Pointer left = new(typeof(int)), up = new(typeof(int));
        Function.Call("GET_POSITION_OF_ANALOGUE_STICKS", 0, left, up, x, y); // -128 to 127
        double Stick(int at) => Math.Abs(at) > 30 ? at / 128.0 * StickDegreesPerSecond * Game.LastFrameTime : 0;
        return (Stick(x), Stick(y));
    }

    /// Call every frame before Update: gives the camera back once the autopilot stops steering.
    public void Tick()
    {
        if (!used)
        {
            look.Stop();
            HandBack(true);
        }
        used = false;
        if (!rendering && camera != null && sinceHandover.ElapsedMilliseconds > BlendMs + 200) Delete();
    }

    bool FirstPerson => settings.LookDistance < 0;

    void TakeOver(Ped me)
    {
        Delete();
        // Keep the view the player has now: same distance, unless one is set, and height.
        var normal = Game.DefaultCamera;
        var from = normal.Position - me.Position;
        float down = (float)Math.Sin(normal.Rotation.X * Math.PI / 180);
        distance = Math.Max(1.5f, Math.Min(6f, new Vector3(from.X, from.Y, 0).Length()));
        height = Math.Max(0.4f, Math.Min(1.2f, from.Z + distance * down));
        camera = new Camera { Position = normal.Position, Rotation = normal.Rotation, FOV = normal.FOV };
        if (!camera.Exists()) return;
        (walker, rendering, cut, lean, headHeight) = (me, true, FirstPerson, 0, 0.65f);
        sinceTakeover.Restart();
        Place(me);
        Function.Call("SET_INTERP_FROM_GAME_TO_SCRIPT", !cut, cut ? 0 : BlendMs);
        camera.Activate();
    }

    /// Not with ATTACH_CAM_TO_PED: with an offset along the compass, the camera strayed from the character in the game.
    void Place(Ped me)
    {
        double h = heading * Math.PI / 180, p = pitch * Math.PI / 180;
        var forward = new Vector3((float)(-Math.Sin(h) * Math.Cos(p)), (float)(Math.Cos(h) * Math.Cos(p)), (float)Math.Sin(p));
        var offset = new Vector3(0, 0, height) - forward * (settings.LookDistance > 0 ? Math.Max(1.5f, (float)settings.LookDistance) : distance);
        offset.Z = Math.Max(offset.Z, -0.6f); // above the ground
        FollowHead(me);
        if (FirstPerson) offset = Natives.Direction(me.Heading) * lean + Natives.Direction(heading) * BeforeHead + new Vector3(0, 0, headHeight + EyesAboveHead);
        placed = me.Position + offset;
        camera!.Position = placed;
        camera.Rotation = new Vector3((float)pitch, 0f, (float)Angle.Difference(heading, 0));
    }

    /// How far the character's head is before and above its middle. It leans forward to run. Smoothed, or the view would bob with each step.
    void FollowHead(Ped me)
    {
        var head = me.GetBonePosition(Bone.Head) - me.Position;
        float before = Vector3.Dot(head, Natives.Direction(me.Heading));
        if (!(Math.Abs(before) < 0.9f && head.Z is > 0.1f and < 1.2f)) return; // also if it is not a number
        float part = (float)(1 - Math.Exp(-Game.LastFrameTime / 0.4));
        lean += (before - lean) * part;
        headHeight += (head.Z - headHeight) * part;
    }

    void HandBack(bool smoothly)
    {
        if (!rendering) return;
        rendering = false;
        smoothly &= !cut && !FirstPerson;
        if (walker is { } ped && ped.Exists() && ped == Natives.Me)
        {
            // So that the normal camera carries on with the same view.
            Function.Call("SET_GAME_CAM_HEADING", (float)Angle.Difference(heading, ped.Heading));
            Function.Call("SET_GAME_CAM_PITCH", (float)pitch);
        }
        Function.Call("SET_INTERP_FROM_SCRIPT_TO_GAME", smoothly, smoothly ? BlendMs : 0);
        if (camera != null && camera.Exists()) camera.Deactivate();
        sinceHandover.Restart();
    }

    /// Notes each change of state, to show why the camera does or does not move. Starts afresh each time.
    void Log(string state)
    {
        if (state == logged) return;
        logged = state;
        Write(state);
    }

    /// Notes where the camera is, and where the picture is really taken from.
    void Sample(Ped me)
    {
        if (sinceSample.ElapsedMilliseconds < 2000) return;
        sinceSample.Restart();
        var shown = Game.CurrentCamera;
        Write(FormattableString.Invariant($"  character {me.Position} facing {me.Heading:0}, camera {placed} facing {heading:0} pitch {pitch:0}, ")
            + (shown != null && shown.Exists() ? FormattableString.Invariant($"shown from {shown.Position} facing {shown.Rotation.Z:0}") : "shown from an unknown camera"));
    }

    void Write(string text)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\r\n";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ModSettings.CameraLogFile)!);
            if (!writing) File.WriteAllText(ModSettings.CameraLogFile, line);
            else File.AppendAllText(ModSettings.CameraLogFile, line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        writing = true;
    }

    void Delete()
    {
        // Not camera.Delete(): that always throws, as it marks the camera as gone and then asks whether it is active.
        if (camera != null && camera.Exists()) Function.Call("DESTROY_CAM", camera);
        camera = null;
    }

    /// Straight back to the normal camera, as before a teleport.
    public void Stop()
    {
        look.Stop();
        HandBack(false);
        Delete();
    }
}

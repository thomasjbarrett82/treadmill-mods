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

    readonly ModSettings settings;
    readonly LookAround look = new(new Random());
    readonly Stopwatch sinceHandover = Stopwatch.StartNew(), sinceTakeover = new(), sinceUser = Stopwatch.StartNew();
    Camera? camera;
    Ped? walker;
    bool rendering, used, failed;
    string logged = "";
    bool writing;
    double heading, pitch;
    float distance, height;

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
        if (UserIsLooking) sinceUser.Restart();
        bool userIsLooking = sinceUser.ElapsedMilliseconds < 100;
        if (userIsLooking) Log("user has the camera");
        (look.Every, look.Hold, look.SideAngle, look.UpAngle) = (settings.LookEvery, settings.LookHold, settings.LookSideAngle, settings.LookUpAngle);

        var eye = me.Position + new Vector3(0, 0, 0.7f);
        look.Eye = (eye.X, eye.Y, eye.Z);
        // Whether a building is in the way is not known: the game has no function for it.
        look.Sights = settings.LookAtSights ? Sight.All : Array.Empty<Sight>();
        var normal = GameCamera;
        var next = look.Update(Game.LastFrameTime, me.Heading, rendering ? heading : normal.Z, rendering ? pitch : normal.X, userIsLooking);
        if (next is not { } aim)
        {
            HandBack(true);
            return;
        }
        (heading, pitch) = aim;
        if (!rendering) TakeOver(me);
        if (!rendering || (sinceTakeover.ElapsedMilliseconds > BlendMs + 1000 && !camera!.isActive))
        {
            failed = true;
            Log("the game did not show our camera: not looking around");
            Stop();
            return;
        }
        Log("looking around" + (look.Target is { } sight ? " at " + sight.Name : ""));
        Place();
    }

    static bool UserIsLooking
    {
        get
        {
            Pointer x = new(typeof(int)), y = new(typeof(int));
            Function.Call("GET_MOUSE_INPUT", x, y);
            if (Math.Abs((int)x) > 2 || Math.Abs((int)y) > 2) return true;
            if (!Function.Call<bool>("IS_USING_CONTROLLER")) return false;
            Pointer left = new(typeof(int)), up = new(typeof(int));
            Function.Call("GET_POSITION_OF_ANALOGUE_STICKS", 0, left, up, x, y); // -128 to 127
            return Math.Abs((int)x) > 30 || Math.Abs((int)y) > 30;
        }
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

    void TakeOver(Ped me)
    {
        Delete();
        // Keep the view the player has now: same distance and height.
        var normal = Game.DefaultCamera;
        var from = normal.Position - me.Position;
        float down = (float)Math.Sin(normal.Rotation.X * Math.PI / 180);
        distance = Math.Max(1.5f, Math.Min(6f, new Vector3(from.X, from.Y, 0).Length()));
        height = Math.Max(0.4f, Math.Min(1.2f, from.Z + distance * down));
        camera = new Camera { Position = normal.Position, Rotation = normal.Rotation, FOV = normal.FOV };
        if (!camera.Exists()) return;
        Function.Call("ATTACH_CAM_TO_PED", camera, me);
        // The offset is along the compass, not the character. The game adds the position when it draws.
        Function.Call("SET_CAM_ATTACH_OFFSET_IS_RELATIVE", camera, false);
        Function.Call("ENABLE_CAM_COLLISION", camera, true);
        (walker, rendering) = (me, true);
        sinceTakeover.Restart();
        Place();
        Function.Call("SET_INTERP_FROM_GAME_TO_SCRIPT", true, BlendMs);
        camera.Activate();
    }

    void Place()
    {
        double h = heading * Math.PI / 180, p = pitch * Math.PI / 180;
        var forward = new Vector3((float)(-Math.Sin(h) * Math.Cos(p)), (float)(Math.Cos(h) * Math.Cos(p)), (float)Math.Sin(p));
        var offset = new Vector3(0, 0, height) - forward * distance;
        offset.Z = Math.Max(offset.Z, -0.6f); // above the ground
        Function.Call("SET_CAM_ATTACH_OFFSET", camera!, offset.X, offset.Y, offset.Z);
        Function.Call("SET_CAM_ROT", camera!, (float)pitch, 0f, (float)Angle.Difference(heading, 0));
    }

    void HandBack(bool smoothly)
    {
        if (!rendering) return;
        rendering = false;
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
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {state}\r\n";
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
        if (camera != null && camera.Exists()) camera.Delete();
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

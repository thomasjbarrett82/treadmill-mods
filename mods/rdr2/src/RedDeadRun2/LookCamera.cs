using System;
using System.Diagnostics;
using System.IO;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// The camera while looking around on autopilot. The game's own camera can only be aimed relative
/// to the character, so it jerks whenever the character turns. This one follows the character's
/// position but is aimed by the compass. Only in third person: in first person the view is left alone.
public sealed class LookCamera
{
    const int BlendMs = 900;

    readonly ModSettings settings;
    readonly LookAround look = new(new Random());
    readonly Stopwatch sinceHandover = Stopwatch.StartNew(), sinceTakeover = new();
    int camera, walker; // 0 = none
    bool rendering, used, failed;
    string logged = "";
    bool writing;
    double heading, pitch;
    float distance, height, shown;

    public LookCamera(ModSettings settings)
    {
        this.settings = settings;
        look.InView = CanSee;
    }

    /// The compass heading of the game's own camera.
    public static float GameHeading => CAM.GET_GAMEPLAY_CAM_ROT(2).Z;

    /// Call every frame in which the autopilot steers, and only then: without autopilot the
    /// normal camera sets the direction.
    public void Update()
    {
        int me = Natives.Me;
        if (!settings.LookAround || failed || (rendering && walker != me)) return;
        if (CAM._IS_IN_FULL_FIRST_PERSON_MODE()) { Log("first person: not looking around"); return; } // Tick gives the camera back
        used = true;
        bool userIsLooking = Math.Abs(PAD.GET_CONTROL_NORMAL(0, (uint)eInputType.LookLR)) > 0.05f || Math.Abs(PAD.GET_CONTROL_NORMAL(0, (uint)eInputType.LookUD)) > 0.05f;
        if (userIsLooking) Log("user has the camera");
        (look.Every, look.Hold, look.SideAngle, look.UpAngle) = (settings.LookEvery, settings.LookHold, settings.LookSideAngle, settings.LookUpAngle);

        var eye = Natives.Position(me) + new Vector3(0, 0, 0.7f);
        look.Eye = (eye.X, eye.Y, eye.Z);
        look.Sights = settings.LookAtSights ? Sight.All : Array.Empty<Sight>();
        var normal = CAM.GET_GAMEPLAY_CAM_ROT(2);
        var next = look.Update(Natives.FrameTime, Natives.Facing(me), rendering ? heading : normal.Z, rendering ? pitch : normal.X, userIsLooking);
        if (next is not { } aim)
        {
            HandBack(true);
            return;
        }
        (heading, pitch) = aim;
        if (!rendering) TakeOver(me, normal);
        if (!rendering || (sinceTakeover.ElapsedMilliseconds > BlendMs + 1000 && CAM.GET_RENDERING_CAM() != camera))
        {
            failed = true;
            Log("the game did not show our camera: not looking around");
            Stop();
            return;
        }
        Log("looking around" + (look.Target is { } sight ? " at " + sight.Name : ""));
        Place(me);
    }

    /// Whether nothing is in the way of a sight. Far away the game has no walls loaded to check for.
    static bool CanSee(Sight sight)
    {
        int me = Natives.Me;
        var hit = Natives.Hit(Natives.Position(me) + new Vector3(0, 0, 0.7f), new Vector3((float)sight.X, (float)sight.Y, (float)sight.Z), me);
        return hit is not { } at || sight.DistanceTo(at.X, at.Y) < sight.Radius;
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
        if (!rendering && camera != 0 && sinceHandover.ElapsedMilliseconds > BlendMs + 200) Delete();
    }

    void TakeOver(int me, Vector3 rotation)
    {
        Delete();
        // Keep the view the player has now: same distance and height.
        var position = CAM.GET_GAMEPLAY_CAM_COORD();
        var from = position - Natives.Position(me);
        float down = (float)Math.Sin(rotation.X * Math.PI / 180);
        distance = Math.Max(1.5f, Math.Min(6f, Natives.Flat(from, new Vector3(0, 0, 0))));
        height = Math.Max(0.4f, Math.Min(1.2f, from.Z + distance * down));
        shown = distance;
        camera = CAM.CREATE_CAM_WITH_PARAMS("DEFAULT_SCRIPTED_CAMERA", position.X, position.Y, position.Z, rotation.X, rotation.Y, rotation.Z, CAM.GET_GAMEPLAY_CAM_FOV(), true, 2);
        if (!CAM.DOES_CAM_EXIST(camera)) { camera = 0; return; }
        (walker, rendering) = (me, true);
        sinceTakeover.Restart();
        Place(me);
        CAM.SET_CAM_ACTIVE(camera, true);
        CAM.RENDER_SCRIPT_CAMS(true, true, BlendMs, true, true, 0);
    }

    void Place(int me)
    {
        double h = heading * Math.PI / 180, p = pitch * Math.PI / 180;
        var forward = new Vector3((float)(-Math.Sin(h) * Math.Cos(p)), (float)(Math.Cos(h) * Math.Cos(p)), (float)Math.Sin(p));
        var head = new Vector3(0, 0, height);

        // Stay in front of walls and above the ground: move in at once, and back out slowly.
        float room = distance, frame = Natives.FrameTime;
        var eyes = Natives.Position(me) + head;
        if (Natives.Hit(eyes, eyes - forward * (distance + 0.3f), me) is { } wall) room = Math.Max(0.6f, (wall - eyes).Length() - 0.3f);
        shown = room < shown ? shown + (room - shown) * Math.Min(1, 15 * frame) : Math.Min(room, shown + 1.5f * frame);

        var offset = head - forward * shown;
        // The offset is along the compass (false), not the character. The game adds the position when it draws.
        CAM.ATTACH_CAM_TO_ENTITY(camera, me, offset.X, offset.Y, offset.Z, false);
        CAM.SET_CAM_ROT(camera, (float)pitch, 0f, (float)Angle.Difference(heading, 0), 2);
    }

    void HandBack(bool smoothly)
    {
        if (!rendering) return;
        rendering = false;
        if (walker == Natives.Me)
        {
            // So that the normal camera carries on with the same view.
            CAM.SET_GAMEPLAY_CAM_RELATIVE_HEADING((float)Angle.Difference(heading, Natives.Facing(walker)), 1);
            CAM.SET_GAMEPLAY_CAM_RELATIVE_PITCH((float)pitch, 1);
        }
        CAM.RENDER_SCRIPT_CAMS(false, smoothly, smoothly ? BlendMs : 0, true, true, 0);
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
        if (camera != 0 && CAM.DOES_CAM_EXIST(camera)) CAM.DESTROY_CAM(camera, false);
        camera = 0;
    }

    /// Straight back to the normal camera: before a teleport, or when the script ends.
    public void Stop()
    {
        look.Stop();
        HandBack(false);
        Delete();
    }
}

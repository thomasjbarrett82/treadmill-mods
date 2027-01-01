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
/// position but is aimed by the compass. In first person it is at the character's eyes.
public sealed class LookCamera
{
    const int BlendMs = 900, HeadBone = 21030;
    /// From the head bone, which is at the bottom of the skull, to just in front of the face, in metres.
    const float EyesForward = 0.2f, EyesUp = 0.08f;
    /// Nothing nearer than this is drawn, such as the character's own nose or hat.
    const float EyesNearClip = 0.1f;
    /// How slowly the eyes follow the head, in seconds. This takes out most of the bobbing.
    const double HeadSeconds = 0.4;

    readonly ModSettings settings;
    readonly LookAround look = new(new Random());
    readonly Stopwatch sinceHandover = Stopwatch.StartNew(), sinceTakeover = new();
    int camera, walker; // 0 = none
    bool rendering, used, failed;
    bool eyes; // our camera is in first person
    Vector3 head; // from the character's middle, smoothed
    readonly Stopwatch sinceViewChange = new();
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

    /// The game shows cinematic views when the controls are left alone, as they are on a treadmill. Call every frame while following it.
    public static void NoCinematic()
    {
        CAM._DISABLE_CINEMATIC_MODE_THIS_FRAME();
        CAM.INVALIDATE_CINEMATIC_VEHICLE_IDLE_MODE();
        if (CAM._IS_IN_CINEMATIC_MODE()) CAM.SET_CINEMATIC_MODE_ACTIVE(false);
    }

    /// Call every frame in which the autopilot steers, and only then: without autopilot the
    /// normal camera sets the direction.
    public void Update()
    {
        int me = Natives.Me;
        if (!settings.LookAround || failed || (rendering && walker != me)) return;
        // While our camera is at the eyes, the game may no longer say that it is in first person. So give the camera back when the user
        // changes the view, and look again a little later.
        if (PAD.IS_CONTROL_JUST_PRESSED(0, (uint)eInputType.NextCamera) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, (uint)eInputType.NextCamera)) sinceViewChange.Restart();
        if (sinceViewChange.IsRunning && sinceViewChange.ElapsedMilliseconds < 1500) { Log("the view is changing"); return; } // Tick gives the camera back
        bool firstPerson = rendering && eyes || CAM._IS_IN_FULL_FIRST_PERSON_MODE();
        if (rendering && eyes != firstPerson) HandBack(false);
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
        if (!rendering) TakeOver(me, normal, firstPerson);
        if (!rendering || (sinceTakeover.ElapsedMilliseconds > BlendMs + 1000 && CAM.GET_RENDERING_CAM() != camera))
        {
            failed = true;
            Log("the game did not show our camera: not looking around");
            Stop();
            return;
        }
        Log((eyes ? "looking around in first person" : "looking around") + (look.Target is { } sight ? " at " + sight.Name : ""));
        if (eyes) PlaceEyes(me);
        else Place(me);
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

    void TakeOver(int me, Vector3 rotation, bool firstPerson)
    {
        Delete();
        eyes = firstPerson;
        head = HeadOffset(me) ?? new Vector3(0, 0, 0.65f);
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
        if (eyes)
        {
            CAM.SET_CAM_NEAR_CLIP(camera, EyesNearClip);
            PlaceEyes(me);
        }
        else Place(me);
        CAM.SET_CAM_ACTIVE(camera, true);
        // First person at once: both cameras are in the same place, and a glide would go through the head.
        CAM.RENDER_SCRIPT_CAMS(true, !eyes, eyes ? 0 : BlendMs, true, true, 0);
    }

    /// Where the head is from the character's middle, or null if the game's answer makes no sense.
    static Vector3? HeadOffset(int me)
    {
        var at = PED.GET_PED_BONE_COORDS(me, HeadBone, 0f, 0f, 0f) - Natives.Position(me);
        return Natives.Flat(at, new Vector3(0, 0, 0)) < 0.9f && at.Z is > 0.1f and < 1.2f ? at : null;
    }

    void PlaceEyes(int me)
    {
        CAM.SET_SCRIPTED_CAMERA_IS_FIRST_PERSON_THIS_FRAME(true);
        if (HeadOffset(me) is { } now) head += (now - head) * (float)(1 - Math.Exp(-Natives.FrameTime / HeadSeconds));
        var middle = new Vector3(0, 0, head.Z + EyesUp);
        var reach = new Vector3(head.X, head.Y, 0) + Natives.Direction(heading) * EyesForward;

        // Do not look through a wall that the character walks against.
        float length = reach.Length(), margin = EyesNearClip + 0.05f;
        if (length > 0.01f)
        {
            var from = Natives.Position(me) + middle;
            if (Natives.Hit(from, from + reach * ((length + margin) / length), me) is { } wall) reach *= Math.Max(0, (wall - from).Length() - margin) / length;
        }
        Show(me, middle + reach);
        // Keeps the game's own camera pointing the same way, for when it takes over again.
        CAM.SET_GAMEPLAY_CAM_RELATIVE_HEADING((float)Angle.Difference(heading, Natives.Facing(me)), 1);
        CAM.SET_GAMEPLAY_CAM_RELATIVE_PITCH((float)pitch, 1);
    }

    void Show(int me, Vector3 offset)
    {
        // The offset is along the compass (false), not the character. The game adds the position when it draws.
        CAM.ATTACH_CAM_TO_ENTITY(camera, me, offset.X, offset.Y, offset.Z, false);
        CAM.SET_CAM_ROT(camera, (float)pitch, 0f, (float)Angle.Difference(heading, 0), 2);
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

        Show(me, head - forward * shown);
    }

    void HandBack(bool smoothly)
    {
        if (!rendering) return;
        rendering = false;
        smoothly &= !eyes;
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

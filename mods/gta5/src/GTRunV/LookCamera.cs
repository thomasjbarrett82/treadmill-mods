using System;
using System.Diagnostics;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;
using GTRunV.Core;

namespace GTRunV;

/// The camera while looking around on autopilot. The game's own camera can only be aimed relative
/// to the character, so it jerks whenever the character turns. This one follows the character's
/// position but is aimed by the compass. In first person it is at the character's eyes. If the game does
/// not show this camera, the game's own is turned instead.
public sealed class LookCamera
{
    const int BlendMs = 900;
    /// From the head bone, which is at the bottom of the skull, to just in front of the face, in metres.
    const float EyesForward = 0.2f, EyesUp = 0.08f;
    /// Nothing nearer than this is drawn, such as the character's own nose or hat.
    const float EyesNearClip = 0.1f;
    /// How slowly the eyes follow the head, in seconds. This takes out most of the bobbing.
    const double HeadSeconds = 0.4;

    readonly ModSettings settings;
    readonly LookAround look = new(new Random());
    readonly TurnLag lag = new();
    readonly Stopwatch sinceReport = Stopwatch.StartNew();
    double worst;
    readonly Stopwatch sinceHandover = Stopwatch.StartNew(), sinceTakeover = new();
    Camera? camera;
    Ped? walker;
    bool rendering, used, failed;
    bool eyes; // our camera is in first person
    Vector3 head; // from the character's middle, smoothed
    string logged = "";
    bool writing;
    double heading, pitch;
    float distance, height, shown;

    public LookCamera(ModSettings settings)
    {
        this.settings = settings;
        look.InView = CanSee;
    }

    /// Call every frame in which the autopilot steers, and only then: without autopilot the
    /// normal camera sets the direction.
    public void Update()
    {
        var me = Game.Player.Character;
        if (!settings.LookAround || (rendering && walker != me)) return;
        used = true;
        float x = Game.GetControlValueNormalized(Control.LookLeftRight), y = Game.GetControlValueNormalized(Control.LookUpDown);
        bool userIsLooking = Math.Abs(x) > 0.05f || Math.Abs(y) > 0.05f;
        if (userIsLooking) Log("user has the camera", $" (input {x:0.00}, {y:0.00})");
        else if (GameplayCamera.IsLookingBehind) Log("looking behind");
        (look.Every, look.Hold, look.SideAngle, look.UpAngle) = (settings.LookEvery, settings.LookHold, settings.LookSideAngle, settings.LookUpAngle);

        var eye = me.Position + new Vector3(0, 0, 0.7f);
        look.Eye = (eye.X, eye.Y, eye.Z);
        look.Sights = settings.LookAtSights ? Sight.All : Array.Empty<Sight>();
        var normal = GameplayCamera.Rotation;
        var next = look.Update(Game.LastFrameTime, me.Heading, rendering ? heading : normal.Z, rendering ? pitch : normal.X, userIsLooking || GameplayCamera.IsLookingBehind);
        if (next is not { } aim)
        {
            lag.Pause();
            HandBack(true);
            return;
        }
        (heading, pitch) = aim;
        if (rendering && sinceTakeover.ElapsedMilliseconds > BlendMs + 1000 && ScriptCameraDirector.RenderingCam != camera) failed = true;
        bool firstPerson = GameplayCamera.FollowPedCamViewMode == CamViewMode.FirstPerson;
        if (!failed)
        {
            if (rendering && eyes != firstPerson) HandBack(false); // the user changed the view
            if (!rendering) TakeOver(me, firstPerson);
            if (rendering)
            {
                Log((eyes ? "looking around in first person" : "looking around") + Watched);
                lag.Pause();
                if (eyes) PlaceEyes(me);
                else Place(me);
                return;
            }
            failed = true; // could not be created
        }
        HandBack(false);
        Log("looking around with the game's camera: the game did not show ours");
        GameplayCamera.RelativeHeading = (float)lag.Update(me.Heading, normal.Z, heading);
        Report();
        GameplayCamera.RelativePitch = (float)pitch;
    }

    string Watched => look.Target is { } sight ? " at " + sight.Name : "";

    /// Whether nothing is in the way of a sight. Far away the game has no walls loaded to check for.
    static bool CanSee(Sight sight)
    {
        var from = Game.Player.Character.Position + new Vector3(0, 0, 0.7f);
        var to = new Vector3((float)sight.X, (float)sight.Y, (float)sight.Z);
        var hit = World.Raycast(from, to, IntersectFlags.Map, Game.Player.Character);
        return !hit.DidHit || sight.DistanceTo(hit.HitPosition.X, hit.HitPosition.Y) < sight.Radius;
    }

    /// Notes how smooth the first-person camera is, at most every 10 seconds.
    void Report()
    {
        worst = Math.Max(worst, Math.Abs(lag.Error));
        if (sinceReport.ElapsedMilliseconds < 10000) return;
        if (worst > 1) Write(FormattableString.Invariant($"the view was off by up to {worst:0.0} degrees; allowing for {lag.Frames:0.00} frames of turning"));
        worst = 0;
        sinceReport.Restart();
    }

    /// Call every frame before Update: gives the camera back once the autopilot stops steering.
    public void Tick()
    {
        if (!used)
        {
            look.Stop();
            lag.Pause();
            HandBack(true);
        }
        used = false;
        if (!rendering && camera != null && sinceHandover.ElapsedMilliseconds > BlendMs + 200) Delete();
    }

    void TakeOver(Ped me, bool firstPerson)
    {
        Delete();
        eyes = firstPerson;
        head = HeadOffset(me);
        // Keep the view the player has now: same distance and height.
        var from = GameplayCamera.Position - me.Position;
        float down = (float)Math.Sin(GameplayCamera.Rotation.X * Math.PI / 180);
        distance = Math.Max(1.5f, Math.Min(6f, new Vector3(from.X, from.Y, 0).Length()));
        height = Math.Max(0.4f, Math.Min(1.2f, from.Z + distance * down));
        shown = distance;
        camera = Camera.Create(ScriptedCameraNameHash.DefaultScriptedCamera, GameplayCamera.Position, GameplayCamera.Rotation, GameplayCamera.FieldOfView, true, EulerRotationOrder.YXZ);
        if (camera == null) return;
        (walker, rendering) = (me, true);
        sinceTakeover.Restart();
        if (eyes)
        {
            // At once: both cameras are in the same place, and on the way there we would see the inside of the head.
            camera.NearClip = EyesNearClip;
            ScriptCameraDirector.StartRendering();
        }
        else ScriptCameraDirector.StartRenderingWithInterp(BlendMs, false);
    }

    static Vector3 HeadOffset(Ped me) => me.Bones[Bone.SkelHead].Position - me.Position;

    Vector3 Forward()
    {
        double h = heading * Math.PI / 180, p = pitch * Math.PI / 180;
        return new Vector3((float)(-Math.Sin(h) * Math.Cos(p)), (float)(Math.Cos(h) * Math.Cos(p)), (float)Math.Sin(p));
    }

    void PlaceEyes(Ped me)
    {
        if (camera == null) return;
        head += (HeadOffset(me) - head) * (float)(1 - Math.Exp(-Game.LastFrameTime / HeadSeconds));
        var middle = new Vector3(0, 0, head.Z + EyesUp);
        var forward = Forward();
        forward.Z = 0;
        forward.Normalize();
        var reach = new Vector3(head.X, head.Y, 0) + forward * EyesForward;

        // Do not look through a wall that the character walks against.
        float length = reach.Length(), margin = EyesNearClip + 0.05f;
        if (length > 0.01f)
        {
            var hit = World.Raycast(me.Position + middle, me.Position + middle + reach * ((length + margin) / length), IntersectFlags.Map | IntersectFlags.Objects, me);
            if (hit.DidHit) reach *= Math.Max(0, hit.HitPosition.DistanceTo(me.Position + middle) - margin) / length;
        }
        Show(me, middle + reach);
        // Keeps the game's own camera pointing the same way, for when it takes over again.
        GameplayCamera.RelativeHeading = (float)Angle.Difference(heading, me.Heading);
        GameplayCamera.RelativePitch = (float)pitch;
    }

    void Show(Ped me, Vector3 offset)
    {
        // The offset is along the compass (false), not the character. The game adds the position when it draws.
        Function.Call(Hash.ATTACH_CAM_TO_ENTITY, camera, me, offset.X, offset.Y, offset.Z, false);
        Function.Call(Hash.SET_CAM_ROT, camera, (float)pitch, 0f, (float)Angle.Difference(heading, 0), 2);
    }

    void Place(Ped me)
    {
        if (camera == null) return;
        var forward = Forward();
        var head = new Vector3(0, 0, height);

        // Stay in front of walls and above the ground: move in at once, and back out slowly.
        float room = distance;
        var hit = World.Raycast(me.Position + head, me.Position + head - forward * (distance + 0.3f), IntersectFlags.Map | IntersectFlags.Objects, me);
        if (hit.DidHit) room = Math.Max(0.6f, hit.HitPosition.DistanceTo(me.Position + head) - 0.3f);
        shown = room < shown ? shown + (room - shown) * Math.Min(1, 15 * Game.LastFrameTime) : Math.Min(room, shown + 1.5f * Game.LastFrameTime);

        Show(me, head - forward * shown);
    }

    void HandBack(bool smoothly)
    {
        if (!rendering) return;
        rendering = false;
        if (walker is { } ped && ped.Exists() && ped == Game.Player.Character)
        {
            // So that the normal camera carries on with the same view.
            GameplayCamera.RelativeHeading = (float)Angle.Difference(heading, ped.Heading);
            GameplayCamera.RelativePitch = (float)pitch;
        }
        if (smoothly && !eyes) ScriptCameraDirector.StopRenderingWithInterp(BlendMs, false);
        else ScriptCameraDirector.StopRendering();
        sinceHandover.Restart();
    }

    /// Notes each change of state, to show why the camera does or does not move. Starts afresh each time.
    void Log(string state, string detail = "")
    {
        if (state == logged) return;
        Write(state + detail);
        logged = state;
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
        if (camera != null && camera.Exists()) camera.Delete();
        camera = null;
    }

    /// Straight back to the normal camera: before a teleport, or when the script ends.
    public void Stop()
    {
        look.Stop();
        HandBack(false);
        Delete();
    }
}

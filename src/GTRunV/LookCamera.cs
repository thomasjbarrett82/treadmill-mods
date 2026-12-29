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
/// position but is aimed by the compass. In first person, or if the game does not show this camera,
/// the game's own is turned instead.
public sealed class LookCamera
{
    const int BlendMs = 900;

    readonly ModSettings settings;
    readonly LookAround look = new(new Random());
    readonly Stopwatch sinceHandover = Stopwatch.StartNew(), sinceTakeover = new();
    Camera? camera;
    Ped? walker;
    bool rendering, used, failed;
    string logged = "";
    double heading, pitch;
    float distance, height, shown;

    public LookCamera(ModSettings settings) => this.settings = settings;

    /// Call every frame in which the autopilot steers, and only then: without autopilot the
    /// normal camera sets the direction.
    public void Update(bool ignoreMouse)
    {
        var me = Game.Player.Character;
        if (!settings.LookAround || (rendering && walker != me)) return;
        used = true;
        float x = Game.GetControlValueNormalized(Control.LookLeftRight), y = Game.GetControlValueNormalized(Control.LookUpDown);
        bool userIsLooking = !ignoreMouse && (Math.Abs(x) > 0.05f || Math.Abs(y) > 0.05f);
        if (userIsLooking) Log("user has the camera", $" (input {x:0.00}, {y:0.00})");
        else if (GameplayCamera.IsLookingBehind) Log("looking behind");
        (look.Every, look.Hold, look.SideAngle, look.UpAngle) = (settings.LookEvery, settings.LookHold, settings.LookSideAngle, settings.LookUpAngle);

        var normal = GameplayCamera.Rotation;
        var next = look.Update(Game.LastFrameTime, me.Heading, rendering ? heading : normal.Z, rendering ? pitch : normal.X, userIsLooking || GameplayCamera.IsLookingBehind);
        if (next is not { } aim)
        {
            HandBack(true);
            return;
        }
        (heading, pitch) = aim;
        if (rendering && sinceTakeover.ElapsedMilliseconds > BlendMs + 1000 && ScriptCameraDirector.RenderingCam != camera) failed = true;
        bool firstPerson = GameplayCamera.FollowPedCamViewMode == CamViewMode.FirstPerson;
        if (!failed && !firstPerson)
        {
            if (!rendering) TakeOver(me);
            if (rendering)
            {
                Log("looking around");
                Place(me);
                return;
            }
            failed = true; // could not be created
        }
        HandBack(false);
        Log(failed ? "looking around with the game's camera: the game did not show ours" : "looking around in first person");
        GameplayCamera.RelativeHeading = (float)Angle.Difference(heading, me.Heading);
        GameplayCamera.RelativePitch = (float)pitch;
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
        var from = GameplayCamera.Position - me.Position;
        float down = (float)Math.Sin(GameplayCamera.Rotation.X * Math.PI / 180);
        distance = Math.Max(1.5f, Math.Min(6f, new Vector3(from.X, from.Y, 0).Length()));
        height = Math.Max(0.4f, Math.Min(1.2f, from.Z + distance * down));
        shown = distance;
        camera = Camera.Create(ScriptedCameraNameHash.DefaultScriptedCamera, GameplayCamera.Position, GameplayCamera.Rotation, GameplayCamera.FieldOfView, true, EulerRotationOrder.YXZ);
        if (camera == null) return;
        (walker, rendering) = (me, true);
        sinceTakeover.Restart();
        ScriptCameraDirector.StartRenderingWithInterp(BlendMs, false);
    }

    void Place(Ped me)
    {
        if (camera == null) return;
        double h = heading * Math.PI / 180, p = pitch * Math.PI / 180;
        var forward = new Vector3((float)(-Math.Sin(h) * Math.Cos(p)), (float)(Math.Cos(h) * Math.Cos(p)), (float)Math.Sin(p));
        var head = new Vector3(0, 0, height);

        // Stay in front of walls and above the ground: move in at once, and back out slowly.
        float room = distance;
        var hit = World.Raycast(me.Position + head, me.Position + head - forward * (distance + 0.3f), IntersectFlags.Map | IntersectFlags.Objects, me);
        if (hit.DidHit) room = Math.Max(0.6f, hit.HitPosition.DistanceTo(me.Position + head) - 0.3f);
        shown = room < shown ? shown + (room - shown) * Math.Min(1, 15 * Game.LastFrameTime) : Math.Min(room, shown + 1.5f * Game.LastFrameTime);

        var offset = head - forward * shown;
        // The offset is along the compass (false), not the character. The game adds the position when it draws.
        Function.Call(Hash.ATTACH_CAM_TO_ENTITY, camera, me, offset.X, offset.Y, offset.Z, false);
        Function.Call(Hash.SET_CAM_ROT, camera, (float)pitch, 0f, (float)Angle.Difference(heading, 0), 2);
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
        if (smoothly) ScriptCameraDirector.StopRenderingWithInterp(BlendMs, false);
        else ScriptCameraDirector.StopRendering();
        sinceHandover.Restart();
    }

    /// Notes each change of state, to show why the camera does or does not move. Starts afresh each time.
    void Log(string state, string detail = "")
    {
        if (state == logged) return;
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {state}{detail}\r\n";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ModSettings.CameraLogFile)!);
            if (logged == "") File.WriteAllText(ModSettings.CameraLogFile, line);
            else File.AppendAllText(ModSettings.CameraLogFile, line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        logged = state;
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

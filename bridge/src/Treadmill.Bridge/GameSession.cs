namespace Treadmill.Bridge;

/// What the game wants from incline control. The bridge's own limits apply as well.
sealed record InclineWish(InclineMode Mode, double Strength = 1, double MinPct = 0, double MaxPct = 100);

/// One walk, from the moment the game starts following the treadmill until it stops: counts distance and time, records
/// the activity and follows the slope with the treadmill's incline. All calls come from the output loop.
sealed class GameSession(SpeedTracker tracker, Clock clock, string folder, ISource? inclineSource, InclineConfig limits, Func<DateTime>? utcNow = null)
{
    public const double MinActivityS = 60;
    const double AutosaveS = 60, NoticeS = 5, PlaceLifeS = 2;

    sealed record Place(double X, double Y, double Z, double? SlopePct, double At);

    readonly Func<DateTime> utcNow = utcNow ?? (() => DateTime.UtcNow);
    readonly InclineFollower follower = new(pct =>
    {
        if (inclineSource == null) return false;
        if (pct is { } wanted) inclineSource.RequestIncline(Math.Clamp(wanted, limits.MinPct, limits.MaxPct));
        else inclineSource.ResetIncline();
        return true;
    });
    InclineWish wish = new(InclineMode.Off);
    string? id;
    Trip trip = new();
    ActivityRecorder? recorder;
    string file = ""; // without an extension
    double savedAt, last = clock(), noticeAt = double.NegativeInfinity;
    string notice = "";
    Place? place;
    bool toldRefused;

    public bool CanIncline => inclineSource is { CodeRefused: false };
    public double? Metres => id == null ? null : trip.Metres;
    public double? MovingS => id == null ? null : trip.MovingSeconds;
    public bool Recording => recorder != null;
    public double SlopePct => follower.GradePct;
    public double? PracticePct => id != null && wish.Mode == InclineMode.Practice ? follower.PracticePct : null;
    /// Something to tell the player, for a few seconds.
    public string Notice => clock() - noticeAt < NoticeS ? notice : "";

    void Tell(string text) => (notice, noticeAt) = (text, clock());

    /// The same id again carries on with the same session, after a lost connection. It can stop recording, but not start.
    public void Begin(string newId, bool record, double lat, double lon)
    {
        if (newId == id)
        {
            if (!record) Discard();
            return;
        }
        End();
        follower.Reset();
        (id, trip, place, savedAt) = (newId, new Trip(), null, 0);
        var now = utcNow();
        recorder = record ? new ActivityRecorder(now, new GeoMap(lat, lon)) : null;
        file = Path.Combine(folder, ActivityFiles.Name(now.ToLocalTime()));
    }

    /// Where the character is, in metres. slopePct: of the ground ahead, or null if unknown or not walking.
    public void Move(double x, double y, double z, double? slopePct) => place = new(x, y, z, slopePct, clock());

    public void SetIncline(InclineWish next) => wish = next;

    public void EndLap() => recorder?.EndLap();

    /// Carries on without recording, and deletes what there is.
    public void Discard()
    {
        if (recorder == null) return;
        recorder = null;
        try
        {
            File.Delete(file + ".fit");
            File.Delete(file + ".tcx");
            Tell("Activity discarded.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Could not delete the activity: " + e.Message); }
    }

    /// Saves the activity and puts the incline back. Harmless if there is no session.
    public void End()
    {
        follower.PutBack();
        if (Save()) Tell("Activity saved: " + Path.GetFileName(file));
        (id, recorder, place) = (null, null, null);
    }

    /// Call often, with the smoothed speed.
    public void Update(double speed)
    {
        double now = clock(), elapsed = Math.Max(now - last, 0);
        last = now;
        if (!toldRefused && inclineSource is { CodeRefused: true })
        {
            toldRefused = true;
            Tell("The treadmill refused the activation code, so there is no incline control. Find the code again in the Bridge menu.");
        }
        if (id == null) return;
        trip.Update(tracker.Sample?.DistanceM, speed > 0, elapsed, tracker.Sample?.Kcal, tracker.Sample?.ClimbM);

        // While the game is paused, or the character is busy, there is no slope to follow.
        double? slope = place is { } p && now - p.At < PlaceLifeS ? p.SlopePct : null;
        double low = Math.Max(wish.MinPct, limits.MinPct), high = Math.Max(low, Math.Min(wish.MaxPct, limits.MaxPct));
        if (low > limits.MaxPct) low = high = limits.MaxPct;
        var mode = wish.Mode == InclineMode.On && !CanIncline ? InclineMode.Off : wish.Mode;
        double? actual = tracker.IsStale(now) ? null : tracker.Sample?.InclinePct;
        follower.Update(now, Math.Min(elapsed, 1), mode, speed > 0 && slope != null, slope ?? follower.GradePct, actual, wish.Strength, low, high);

        if (recorder == null || place is not { } at) return;
        recorder.Update(utcNow(), elapsed, speed > 0, trip.Metres, speed, at.X, at.Y, at.Z, follower.GradePct, trip.Kcal, trip.Climb);
        if (recorder.MovingSeconds - savedAt < AutosaveS) return;
        savedAt = recorder.MovingSeconds;
        Save();
    }

    /// Returns false if there was too little to keep, or it could not be written.
    bool Save()
    {
        if (recorder == null || recorder.MovingSeconds < MinActivityS) return false;
        // Not &&: one failing must not skip the other.
        return Write(file + ".fit", recorder.ToFit()) & Write(file + ".tcx", recorder.ToTcx());
    }

    bool Write(string path, byte[] content)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path + ".tmp", content);
            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not save the activity: {e.Message}");
            Tell("Could not save the activity: " + e.Message);
            return false;
        }
    }

    /// Deletes old activities. Call once.
    public void Purge()
    {
        try
        {
            int deleted = ActivityFiles.Purge(folder, utcNow().ToLocalTime());
            if (deleted > 0) Tell($"Deleted {deleted} activity files older than {ActivityFiles.KeepDays} days.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // next time
    }
}

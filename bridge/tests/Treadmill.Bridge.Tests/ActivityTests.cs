using Xunit;

namespace Treadmill.Bridge.Tests;

public class ActivityTests
{
    [Fact]
    public void Trip_counts_from_switch_on_and_survives_a_counter_reset()
    {
        var trip = new Trip();
        trip.Update(null, false, 1);
        trip.Update(100, true, 1);
        trip.Update(150, true, 1);
        trip.Update(null, false, 1);
        trip.Update(150, false, 1);
        trip.Update(10, true, 1);
        Assert.Equal((60.0, 3.0), (trip.Metres, trip.MovingSeconds));
    }

    [Fact]
    public void Trip_counts_calories_like_distance()
    {
        var trip = new Trip();
        trip.Update(100, true, 1);
        Assert.Null(trip.Kcal); // not every treadmill reports them
        trip.Update(100, true, 1, 40); // burned before the session
        Assert.Equal(0, trip.Kcal);
        trip.Update(150, true, 1, 45.5);
        trip.Update(150, false, 1, 45.5); // a pause keeps the counter
        trip.Update(null, false, 1);
        trip.Update(0, false, 1, 0); // a full stop resets it
        trip.Update(10, true, 1, 2);
        Assert.Equal(7.5, trip.Kcal);
    }

    [Fact]
    public void Trip_counts_the_climb_like_distance()
    {
        var trip = new Trip();
        trip.Update(100, true, 1, 40);
        Assert.Null(trip.Climb); // not every treadmill reports it
        trip.Update(100, true, 1, 40, 3); // climbed before the session
        Assert.Equal(0, trip.Climb);
        trip.Update(150, true, 1, 40, 5);
        trip.Update(150, false, 1, 40, 5);
        trip.Update(0, false, 1, 0, 0);
        trip.Update(10, true, 1, 0, 0.5);
        Assert.Equal(2.5, trip.Climb);
    }

    [Fact]
    public void What_the_treadmill_does_not_report_is_left_out_of_the_fit_file()
    {
        var start = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
        var recorder = new ActivityRecorder(start, new GeoMap(0, 0));
        for (int i = 1; i <= 100; i++) recorder.Update(start.AddSeconds(i), 1, true, i, 1, 0, 0, 0, 0);
        var messages = new Dynastream.Fit.FitListener();
        var decoder = new Dynastream.Fit.Decode();
        decoder.MesgEvent += messages.OnMesg;
        using var file = new MemoryStream(recorder.ToFit());
        Assert.True(decoder.Read(file));
        var (session, lap) = (messages.FitMessages.SessionMesgs.Single(), messages.FitMessages.LapMesgs.Single());
        Assert.Equal(100f, session.GetTotalDistance());
        Assert.Equal(new ushort?[4], new[] { session.GetTotalAscent(), session.GetTotalCalories(), lap.GetTotalAscent(), lap.GetTotalCalories() });
    }

    [Fact]
    public void Old_activities_are_deleted_and_nothing_else()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gtrunv-" + Guid.NewGuid());
        var now = new DateTime(2027, 2, 1, 12, 0, 0);
        Assert.Equal(0, ActivityFiles.Purge(folder, now)); // no folder yet
        Directory.CreateDirectory(folder);
        try
        {
            string old = ActivityFiles.Name(now.AddDays(-31)), recent = ActivityFiles.Name(now.AddDays(-29));
            foreach (string name in new[] { old + ".fit", old + ".tcx", old + ".txt", old + " best.fit", "my run.fit", recent + ".fit", recent + ".tcx" })
                File.WriteAllText(Path.Combine(folder, name), "");
            Assert.Equal(2, ActivityFiles.Purge(folder, now));
            Assert.Equal(new[] { old + " best.fit", old + ".txt", recent + ".fit", recent + ".tcx", "my run.fit" }.OrderBy(n => n),
                Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).OrderBy(n => n));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Map_matches_gtbikev()
    {
        // The start of course 1 and the first point of GTBikeV's activity file for it.
        var (lat, lon) = new GeoMap(GeoMap.DefaultLat, GeoMap.DefaultLong).At(1988, 3739.28);
        Assert.Equal(-19.07277, lat, 3);
        Assert.Equal(-169.85207, lon, 3);
    }

    [Fact]
    public void Activity_decodes_with_garmins_library()
    {
        var start = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
        var recorder = new ActivityRecorder(start, new GeoMap(GeoMap.DefaultLat, GeoMap.DefaultLong));
        double metres = 0;
        for (int i = 1; i <= 4000; i++) // 20 Hz: 100 s walking, 50 s stopped, 50 s walking
        {
            bool moving = i is <= 2000 or > 3000;
            if (moving) metres += 2 * 0.05;
            recorder.Update(start.AddSeconds(i * 0.05), 0.05, moving, metres, moving ? 2 : 0, i, -i, i < 100 ? -600 : 30, -2.5, metres / 10, metres / 20);
            if (i == 3500) recorder.EndLap();
            if (i == 1000) recorder.ToFit(); // an autosave must not disturb the recording
        }
        recorder.EndLap();
        for (int i = 1; i <= 600; i++) // ten minutes of standing about afterwards belongs to no lap
            recorder.Update(start.AddSeconds(200 + i), 1, false, metres, 0, 0, 0, 0, 0);
        using var file = new MemoryStream(recorder.ToFit());

        var decoder = new Dynastream.Fit.Decode();
        Assert.True(decoder.IsFIT(file));
        Assert.True(decoder.CheckIntegrity(file));
        var messages = new Dynastream.Fit.FitListener();
        var broadcaster = new Dynastream.Fit.MesgBroadcaster();
        decoder.MesgEvent += broadcaster.OnMesg;
        decoder.MesgDefinitionEvent += broadcaster.OnMesgDefinition;
        broadcaster.MesgEvent += messages.OnMesg;
        file.Position = 0;
        Assert.True(decoder.Read(file));
        var fit = messages.FitMessages;

        Assert.Equal(Dynastream.Fit.File.Activity, fit.FileIdMesgs.Single().GetType());
        Assert.InRange(fit.RecordMesgs.Count, 145, 152);
        var last = fit.RecordMesgs.Last();
        Assert.InRange(last.GetDistance()!.Value, 297, 300.1);
        Assert.Equal(2f, last.GetSpeed());
        Assert.Equal(30f, last.GetAltitude());
        Assert.Equal(-2.5f, last.GetGrade());
        Assert.InRange(last.GetPositionLat()!.Value * 180.0 / int.MaxValue, -19.15, -19.14);
        Assert.Equal(4, fit.EventMesgs.Count); // start, stop, start, stop
        var session = fit.SessionMesgs.Single();
        Assert.Equal((Dynastream.Fit.Sport.Running, Dynastream.Fit.SubSport.VirtualActivity), (session.GetSport(), session.GetSubSport()));
        Assert.Equal(300, session.GetTotalDistance()!.Value, 0);
        Assert.Equal(150, session.GetTotalTimerTime()!.Value, 0);
        Assert.Equal(800, session.GetTotalElapsedTime()!.Value, 0);
        Assert.Equal((ushort)2, session.GetNumLaps());
        Assert.Equal(300, fit.LapMesgs.Sum(l => l.GetTotalDistance()!.Value), 0);
        Assert.Equal(200, fit.LapMesgs.Sum(l => l.GetTotalElapsedTime()!.Value), 0);
        Assert.Equal((ushort)30, session.GetTotalCalories());
        Assert.Equal(new ushort?[] { 25, 5 }, fit.LapMesgs.Select(l => l.GetTotalCalories()));
        Assert.Equal((ushort)15, session.GetTotalAscent());
        Assert.Equal(15, fit.LapMesgs.Sum(l => l.GetTotalAscent()!.Value), 1.0);
        Assert.Single(fit.ActivityMesgs);
    }

    [Fact]
    public void Activity_exports_to_tcx()
    {
        var culture = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE"); // decimal commas
        try
        {
            var start = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
            var recorder = new ActivityRecorder(start, new GeoMap(GeoMap.DefaultLat, GeoMap.DefaultLong));
            double metres = 0;
            for (int i = 1; i <= 200; i++) // 100 s walking, 50 s stopped, 50 s walking
            {
                bool moving = i is <= 100 or > 150;
                if (moving) metres += 1.5;
                recorder.Update(start.AddSeconds(i), 1, moving, metres, moving ? 1.5 : 0, i, -i, 30.25, 0, metres / 9);
                if (i == 180) recorder.EndLap();
            }
            var file = System.Xml.Linq.XDocument.Load(new MemoryStream(recorder.ToTcx()));
            System.Xml.Linq.XNamespace ns = "http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2";
            var activity = file.Root!.Element(ns + "Activities")!.Element(ns + "Activity")!;
            Assert.Equal("Running", activity.Attribute("Sport")!.Value);
            Assert.Equal("2026-12-26T12:00:00.000Z", activity.Element(ns + "Id")!.Value);
            var laps = activity.Elements(ns + "Lap").ToList();
            Assert.Equal(new[] { 2, 1 }, laps.Select(l => l.Elements(ns + "Track").Count())); // the stop splits the first lap
            Assert.Equal(new[] { 195.0, 30.0 }, laps.Select(l => (double)l.Element(ns + "DistanceMeters")!));
            Assert.Equal(new[] { "22", "3" }, laps.Select(l => l.Element(ns + "Calories")!.Value)); // whole numbers only
            Assert.Equal(new[] { 130.0, 20.0 }, laps.Select(l => (double)l.Element(ns + "TotalTimeSeconds")!));
            var points = activity.Descendants(ns + "Trackpoint").ToList();
            Assert.Equal(150, points.Count);
            Assert.Equal(225, (double)points.Last().Element(ns + "DistanceMeters")!);
            Assert.Equal("1.5", points.Last().Descendants().Last().Value);
            Assert.InRange((double)points.Last().Descendants(ns + "LatitudeDegrees").Single(), -19.109, -19.108);
            if (Environment.GetEnvironmentVariable("GTRUNV_TCX_OUT") is { Length: > 0 } path) File.WriteAllBytes(path, recorder.ToTcx()); // to check against the schema
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
    }
}

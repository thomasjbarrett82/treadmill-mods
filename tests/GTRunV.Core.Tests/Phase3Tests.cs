using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GTRunV.Core;
using Xunit;

public class Phase3Tests
{
    static string Courses([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "courses");

    [Fact]
    public void Loads_every_bundled_course()
    {
        var library = CourseLibrary.Load(new[] { Courses(), Courses(), @"C:\no such folder", "bad|path" });
        Assert.Equal(40, library.Courses.Count);
        Assert.Equal(15, library.Courses.Count(c => c.ForRunning)); // 14, and one the index does not list
        Assert.All(library.Courses, c => Assert.NotNull(c.Description)); // the menu fails on null
        Assert.Equal(155 * 2, library.Destinations.Count);
        var alamo = library.Courses.Single(c => c.Name == "Alamo Sea");
        Assert.Equal((17, 1988f, true), (alamo.WayPointList.Count, alamo.StartPoint.X, alamo.ForRunning));
        Assert.Contains(library.Courses, c => c.WayPointList.Any(w => !w.Routed));
        Assert.All(library.Courses.SelectMany(c => c.WayPointList), w => Assert.InRange(w.Range, 5, 20));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"Name\":\"x\"}")]
    [InlineData("{\"Name\":\"x\",\"StartPoint\":{\"X\":1,\"Y\":2,\"Z\":3},\"WayPointList\":[]}")]
    [InlineData("{\"Name\":\"x\",\"StartPoint\":{\"X\":1,\"Y\":2,\"Z\":3},\"WayPointList\":[null]}")]
    [InlineData("{\"Name\":\"x\",\"StartPoint\":null,\"WayPointList\":[{\"X\":1,\"Y\":2,\"Z\":3}]}")]
    [InlineData("{\"Name\":\"x\",\"StartPoint\":{\"X\":\"a\",\"Y\":2,\"Z\":3},\"WayPointList\":[{\"X\":1,\"Y\":2,\"Z\":3}]}")]
    public void Rejects_what_is_not_a_course(string text) => Assert.Null(Course.Parse(text));

    [Fact]
    public void Progress_advances_through_a_course_and_is_remembered()
    {
        var course = CourseLibrary.Load(new[] { Courses() }).Courses.Single(c => c.Name == "Alamo Sea");
        var progress = new CourseProgress(course, 15);
        Assert.False(progress.Update(0, 0));
        var last = course.WayPointList[16];
        Assert.False(progress.Update(last.X, last.Y)); // not out of order
        Assert.True(progress.Update(course.WayPointList[15].X + 3, course.WayPointList[15].Y));
        Assert.True(progress.Update(last.X, last.Y));
        Assert.True(progress.Finished);
        Assert.False(progress.Update(last.X, last.Y));
        Assert.Equal(0, new CourseProgress(course, 99).Index);
        Assert.Same(course.StartPoint, course.StartFor(0));
        Assert.Same(course.WayPointList[2], course.StartFor(3));

        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "p.txt");
        new ProgressStore(path).Set("A course = 5", 3);
        new ProgressStore(path).Set("Other", 2);
        var store = new ProgressStore(path);
        Assert.Equal((3, 2, 0), (store.Get("A course = 5"), store.Get("Other"), store.Get("none")));
        store.Set("Other", 0);
        Assert.Equal(0, new ProgressStore(path).Get("Other"));
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    /// Runs a follower against a treadmill that does as asked, at 5 Hz.
    sealed class InclineRig
    {
        public readonly System.Collections.Generic.List<double?> Sent = new();
        public readonly InclineFollower Follower;
        public double Actual, Now, Max = 6;
        public bool Online = true, Lost;

        public InclineRig() => Follower = new InclineFollower(pct =>
        {
            if (!Online) return false;
            Sent.Add(pct);
            if (!Lost) Actual = pct ?? 0;
            return true;
        });

        public void Run(double seconds, double grade, InclineMode mode = InclineMode.On, bool moving = true)
        {
            for (double end = Now + seconds; Now < end; Now += 0.2)
                Follower.Update(Now, 0.2, mode, moving, grade, Actual, 1, 0, Max);
        }
    }

    [Fact]
    public void Incline_is_limited_in_size_step_and_rate()
    {
        var rig = new InclineRig();
        rig.Run(100, 0);
        Assert.Empty(rig.Sent); // flat ground
        var random = new Random(1);
        double before = 0, at = -100;
        for (int i = 0; i < 20000; i++)
        {
            int count = rig.Sent.Count;
            rig.Run(0.1, i < 5000 ? 40 : random.NextDouble() * 200 - 100);
            if (rig.Sent.Count == count) continue;
            Assert.InRange(rig.Actual, 0, 6);
            Assert.InRange(Math.Abs(rig.Actual - before), 0.5, 2);
            Assert.True(rig.Now - at > 9.9);
            (before, at) = (rig.Actual, rig.Now);
            if (i == 4999) Assert.Equal(6, rig.Actual);
        }
        Assert.True(rig.Sent.Count > 10);
        int sent = rig.Sent.Count;
        rig.Run(1, double.NaN);
        Assert.False(double.IsNaN(rig.Follower.GradePct));
        Assert.InRange(rig.Sent.Count, sent, sent + 1);
    }

    [Theory]
    [InlineData(InclineMode.Off)]
    [InlineData(InclineMode.Practice)]
    public void Turning_incline_control_off_puts_the_treadmill_back_once(InclineMode mode)
    {
        var rig = new InclineRig();
        rig.Run(60, 5);
        Assert.Equal(5, rig.Actual);
        rig.Online = false;
        rig.Run(5, 5, mode, moving: false); // even with the belt stopped, and until it gets through
        rig.Online = true;
        int sent = rig.Sent.Count;
        rig.Run(60, 5, mode);
        rig.Follower.PutBack();
        Assert.Equal(new double?[] { null }, rig.Sent.Skip(sent));
    }

    [Fact]
    public void Practice_never_touches_the_treadmill()
    {
        var rig = new InclineRig { Actual = 5 };
        rig.Run(60, 4, InclineMode.Practice);
        Assert.Equal(4, rig.Follower.PracticePct);
        rig.Follower.PutBack();
        rig.Run(10, 4, InclineMode.Off);
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public void Incline_waits_for_the_belt_and_repeats_lost_requests()
    {
        var rig = new InclineRig { Lost = true };
        rig.Run(60, 2, moving: false);
        Assert.Empty(rig.Sent);
        rig.Run(35, 2);
        Assert.InRange(rig.Sent.Count, 3, 4);
        rig.Lost = false;
        rig.Run(40, 2);
        Assert.Equal(2, rig.Actual);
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
            recorder.Update(start.AddSeconds(i * 0.05), 0.05, moving, metres, moving ? 2 : 0, i, -i, i < 100 ? -600 : 30, -2.5);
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
                recorder.Update(start.AddSeconds(i), 1, moving, metres, moving ? 1.5 : 0, i, -i, 30.25, 0);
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

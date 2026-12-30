using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RedDeadRun2.Core;
using Xunit;

public class CourseTests
{
    static string Courses([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "courses");

    [Fact]
    public void Loads_every_bundled_course()
    {
        var library = CourseLibrary.Load(new[] { Courses(), Courses(), @"C:\no such folder", "bad|path" });
        Assert.Equal(10, library.Courses.Count);
        Assert.All(library.Courses, c => { Assert.True(c.ForRunning); Assert.Contains(" miles in straight lines", c.Description); });
        Assert.Equal(7, library.Courses.Single(c => c.Name == "Saint Denis Loop").WayPointList.Count);
        // The waypoints are buildings beside the road.
        Assert.All(library.Courses.SelectMany(c => c.WayPointList), w => Assert.True(w.Routed));
        Assert.All(library.Courses.SelectMany(c => c.WayPointList), w => Assert.InRange(w.Range, 40, 60));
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
        var course = CourseLibrary.Load(new[] { Courses() }).Courses.Single(c => c.Name == "Saint Denis Loop");
        var progress = new CourseProgress(course, 5);
        Assert.False(progress.Update(0, 0));
        var last = course.WayPointList[6];
        Assert.False(progress.Update(last.X, last.Y)); // not out of order
        Assert.True(progress.Update(course.WayPointList[5].X + 3, course.WayPointList[5].Y));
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
}

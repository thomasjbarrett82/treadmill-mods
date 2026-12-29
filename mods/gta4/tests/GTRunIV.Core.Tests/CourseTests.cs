using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GTRunIV.Core;
using Xunit;

public class CourseTests
{
    static string Courses([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "courses");

    [Fact]
    public void Loads_every_bundled_course()
    {
        var library = CourseLibrary.Load(new[] { Courses(), Courses(), @"C:\no such folder", "bad|path" });
        Assert.Equal(10, library.Courses.Count);
        Assert.All(library.Courses, c => { Assert.True(c.ForRunning); Assert.EndsWith(" miles.", c.Description); });
        Assert.Equal(89 * 2, library.Destinations.Count);
        Assert.Equal(21, library.Courses.Single(c => c.Name == "Algonquin Grand Loop").WayPointList.Count);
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
        var course = CourseLibrary.Load(new[] { Courses() }).Courses.Single(c => c.Name == "Algonquin Grand Loop");
        var progress = new CourseProgress(course, 19);
        Assert.False(progress.Update(0, 0));
        var last = course.WayPointList[20];
        Assert.False(progress.Update(last.X, last.Y)); // not out of order
        Assert.True(progress.Update(course.WayPointList[19].X + 3, course.WayPointList[19].Y));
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

    [Fact]
    public void Wandering_prefers_some_destinations_but_always_finds_one()
    {
        var library = CourseLibrary.Load(new[] { Courses() });
        var random = new Random(1);
        for (int i = 0; i < 50; i++)
        {
            var to = library.RandomDestination(0, 0, random, d => d.X > 0)!;
            Assert.True(to.X > 0);
            Assert.InRange(to.FlatDistanceTo(0, 0), 400, 3000);
        }
        Assert.NotNull(library.RandomDestination(0, 0, random, _ => false));
        Assert.NotNull(library.RandomDestination(9000, 9000, random, _ => true));
        Assert.Null(new CourseLibrary().RandomDestination(0, 0, random, _ => true));
    }
}

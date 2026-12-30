namespace CourseBuilder;

/// The way from one waypoint to the next. Problem: why the autopilot cannot get there. Warning: what may go wrong. Both may be empty.
public sealed record Leg(List<Vec> Line, double Metres, string Problem = "", string Warning = "")
{
    /// Where RoadGuide leaves the road for the destination.
    const double Lookahead = 25;

    /// As the autopilot goes: the mods' RoadGuide, without the edge of the road or the sidewalk, which only the game knows.
    public static Leg Find(World world, Vec from, Vec to, bool routed)
    {
        if (!routed) return Straight(from, to);
        const string NoWay = "has no road, so the autopilot heads straight there, over whatever is in between";
        if (world.Nearest(from.X, from.Y, from.Z) is not { } start || world.Nearest(to.X, to.Y, to.Z) is not { } end) return Straight(from, to) with { Warning = NoWay };
        if (start.Id == end.Id) return Straight(from, to);
        var search = new RoadSearch(world.Streets, start, end);
        while (!search.Done) search.Run(10000);
        if (search.Result is not { Count: > 1 } nodes) return Straight(from, to) with { Warning = NoWay };

        var route = new RoadRoute(nodes);
        route.Update(from.X, from.Y);
        double begin = route.Progress, all = route.Progress + route.Remaining, leave = begin;
        Vec At(double metres) { var p = route.PointAt(metres); return new(p.X, p.Y, p.Z); }
        while (all - leave >= Lookahead && At(leave).Flat(to) >= Lookahead) leave += 2;
        leave = Math.Min(leave, all);
        var line = new List<Vec> { from };
        double join = Math.Min(begin + Lookahead, leave);
        if (from.Flat(At(begin)) < 5) join = begin; // on the road already
        line.Add(At(join));
        line.AddRange(route.After(join).TakeWhile(n => leave < all || n.Id != nodes[^1].Id).Select(Vec.Of));
        if (leave < all)
        {
            int late = route.After(leave).Count(); // those are not passed
            line.RemoveRange(Math.Max(2, line.Count - late), Math.Min(late, line.Count - 2));
        }
        line.Add(At(leave));
        double off = Math.Max(from.Flat(line[1]), line[^1].Flat(to));
        line.Add(to);
        line = line.Where((p, i) => i == 0 || i == line.Count - 1 || p.Flat(line[i - 1]) > 0.1).ToList();
        double highway = 0;
        for (int i = 1; i < nodes.Count; i++)
            if (nodes[i - 1].Cost >= 4 && nodes[i].Cost >= 4) highway += Vec.Of(nodes[i - 1]).Flat(Vec.Of(nodes[i]));
        return new(line, Length(line), Warning:
            off > 80 ? $"is off the road for {off:0} m, straight over whatever is in between" :
            highway > 100 ? $"goes along a highway for {highway:0} m, among the cars" : "");
    }

    static Leg Straight(Vec from, Vec to)
    {
        int parts = Math.Max(1, (int)Math.Ceiling(from.Flat(to) / 5));
        return new([.. Enumerable.Range(0, parts + 1).Select(i => Vec.Between(from, to, (double)i / parts))], from.Flat(to));
    }

    static double Length(List<Vec> line) => line.Zip(line.Skip(1), (a, b) => a.Flat(b)).Sum();
}

/// A whole course in figures. Points are evenly spaced, for a chart. Steepest is in percent over 20 m, and negative downhill.
public sealed record Profile(List<(double Metres, Vec At)> Points, double Metres, double Climb, double Descent, double Steepest)
{
    public const int MostPoints = 600;

    public static Profile Of(List<Vec> line)
    {
        const double Step = 5;
        var at = new List<double>();
        foreach (var _ in line) at.Add(at.Count == 0 ? 0 : at[^1] + line[at.Count - 1].Flat(line[at.Count]));
        double metres = at.Count == 0 ? 0 : at[^1];
        if (metres < 1) return new([], metres, 0, 0, 0);
        Vec PointAt(double m)
        {
            int i = at.BinarySearch(m);
            if (i >= 0) return line[i];
            i = Math.Clamp(~i, 1, line.Count - 1);
            return Vec.Between(line[i - 1], line[i], (Math.Clamp(m, 0, metres) - at[i - 1]) / Math.Max(at[i] - at[i - 1], 0.01));
        }

        // Small bumps are not climbing.
        int count = (int)(metres / Step) + 1;
        double climb = 0, descent = 0, steepest = 0, before = 0;
        for (int i = 0; i < count; i++)
        {
            double smooth = Enumerable.Range(-2, 5).Average(j => PointAt(Math.Clamp((i + j) * Step, 0, metres)).Z);
            if (i > 0) { if (smooth > before) climb += smooth - before; else descent += before - smooth; }
            before = smooth;
        }
        for (double m = 0; m + 20 <= metres; m += Step)
            if ((PointAt(m + 20).Z - PointAt(m).Z) * 5 is var slope && Math.Abs(slope) > Math.Abs(steepest)) steepest = slope;
        int shown = Math.Clamp(count, 2, MostPoints);
        return new([.. Enumerable.Range(0, shown).Select(i => metres * i / (shown - 1)).Select(m => (m, PointAt(m)))], metres, climb, descent, steepest);
    }
}

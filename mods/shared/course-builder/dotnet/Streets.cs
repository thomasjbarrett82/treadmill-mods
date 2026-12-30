namespace CourseBuilder;

/// The game's roads as lines, and what lies near a place. Does not change, so several threads can use it.
public sealed class Streets : IRoadMap
{
    const double Cell = 128;

    public readonly record struct Line(RoadNode A, RoadNode B, int Island);
    /// A point on a road, and how far that is from the place.
    readonly record struct Hit(Vec At, double Metres, int Island);

    readonly Dictionary<int, RoadNode[]> links;
    readonly Dictionary<int, int> islands = [];
    readonly Dictionary<(int, int), List<int>> grid = [];

    public Streets(IReadOnlyCollection<RoadNode> nodes, Func<RoadNode, IEnumerable<RoadNode>> next)
    {
        Nodes = nodes;
        links = nodes.ToDictionary(n => n.Id, n => next(n).Where(o => o.Id != n.Id).ToArray());
        // Which roads hang together. A few links go only one way.
        var both = nodes.ToDictionary(n => n.Id, _ => new List<int>());
        foreach (var (id, to) in links)
            foreach (var o in to)
                if (both.TryGetValue(o.Id, out var back)) { both[id].Add(o.Id); back.Add(id); }
        int count = 0;
        var open = new Stack<int>();
        foreach (int start in both.Keys)
        {
            if (!islands.TryAdd(start, count)) continue;
            for (open.Push(start); open.Count > 0;)
                foreach (int o in both[open.Pop()])
                    if (islands.TryAdd(o, count)) open.Push(o);
            count++;
        }
        var lines = new List<Line>();
        var seen = new HashSet<(int, int)>();
        foreach (var a in nodes)
            foreach (var b in links[a.Id])
                if (islands.ContainsKey(b.Id) && seen.Add((Math.Min(a.Id, b.Id), Math.Max(a.Id, b.Id)))) lines.Add(new(a, b, islands[a.Id]));
        Lines = lines;
        for (int i = 0; i < lines.Count; i++)
        {
            var (a, b, _) = lines[i];
            for (int x = Of(Math.Min(a.X, b.X)); x <= Of(Math.Max(a.X, b.X)); x++)
                for (int y = Of(Math.Min(a.Y, b.Y)); y <= Of(Math.Max(a.Y, b.Y)); y++)
                    (grid.TryGetValue((x, y), out var cell) ? cell : grid[(x, y)] = []).Add(i);
        }
    }

    public IReadOnlyCollection<RoadNode> Nodes { get; }
    public IReadOnlyList<Line> Lines { get; }
    public IEnumerable<RoadNode> Neighbours(RoadNode node) => links.TryGetValue(node.Id, out var to) ? to : [];

    static int Of(double v) => (int)Math.Floor(v / Cell);

    IEnumerable<Hit> Near(double x, double y, double radius)
    {
        var place = new Vec(x, y, 0);
        var seen = new HashSet<int>();
        for (int cx = Of(x - radius); cx <= Of(x + radius); cx++)
            for (int cy = Of(y - radius); cy <= Of(y + radius); cy++)
                foreach (int i in grid.GetValueOrDefault((cx, cy)) ?? [])
                {
                    if (!seen.Add(i)) continue;
                    Vec a = Vec.Of(Lines[i].A), b = Vec.Of(Lines[i].B);
                    double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
                    var at = Vec.Between(a, b, length < 0.01 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / length, 0, 1));
                    if (at.Flat(place) is var metres && metres <= radius) yield return new(at, metres, Lines[i].Island);
                }
    }

    int? IslandAt(Vec at) => Near(at.X, at.Y, 100).OrderBy(h => h.Metres + 3 * Math.Abs(h.At.Z - at.Z)).Select(h => (int?)h.Island).FirstOrDefault();

    /// Where a click on the map means, and whether one can walk there from the start, or null if there is no road near. exact: right there,
    /// not on the road. height: of the places around it, for where roads lie above each other.
    public (Vec At, bool Connected)? Snap(double x, double y, bool exact, Vec? from, double? height)
    {
        const double Click = 60, Beside = 600; // how far from a road the autopilot still finds it
        int? island = from is { } f ? IslandAt(f) : null;
        var near = Near(x, y, exact ? Beside : Click).OrderBy(h => h.Metres).ToList();
        if (near.Count == 0) return null;
        int found = near.FindIndex(h => h.Island == island);
        var hit = near[Math.Max(found, 0)];
        bool connected = island == null || found >= 0;
        if (height is { } z)
        {
            var levels = Levels(hit.At, connected ? from : null);
            if (levels.Count > 1) hit = hit with { At = levels.MinBy(l => Math.Abs(l.Z - z)) };
        }
        return (exact ? new Vec(x, y, hit.At.Z) : hit.At, connected);
    }

    /// The roads above and below each other at a place, from the lowest one up. from: only those that can be walked to from there.
    public List<Vec> Levels(Vec at, Vec? from)
    {
        const double Side = 10, Between = 4;
        int? island = from is { } f ? IslandAt(f) : null;
        var levels = new List<Vec>();
        foreach (var hit in Near(at.X, at.Y, Side).Where(h => island == null || h.Island == island).OrderBy(h => h.At.Z))
        {
            if (levels.Count == 0 || hit.At.Z - levels[^1].Z >= Between) levels.Add(hit.At);
            else if (hit.Metres < levels[^1].Flat(at)) levels[^1] = hit.At;
        }
        return levels;
    }
}

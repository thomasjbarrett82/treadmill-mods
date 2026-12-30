using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace CourseBuilder;

/// Something flat on the map under the roads, in metres.
public sealed record Shape(PointF[] Corners, Color Colour, bool Outline);

/// Draws the map: the roads, over whatever else the game's files show.
public sealed class Picture
{
    static readonly Color Nothing = Color.FromArgb(0x2B, 0x33, 0x38), Land = Color.FromArgb(0x8E, 0x8A, 0x74), Street = Color.FromArgb(0xE9, 0xE4, 0xD2),
        Edge = Color.FromArgb(0x55, 0x55, 0x50), Alley = Color.FromArgb(0xC9, 0xC2, 0xAA), Highway = Color.FromArgb(0xE0, 0xA8, 0x58), Crosswalk = Color.FromArgb(0x4C, 0x86, 0xA8);

    readonly (Shape Shape, RectangleF Box)[] shapes;
    readonly (PointF A, PointF B, float Width, Color Colour)[] roads;
    readonly (PointF A, PointF B)[] crosswalks;
    readonly Color background;

    /// water: what is not land is known to be sea.
    public Picture(Streets streets, IEnumerable<Shape>? shapes = null, IEnumerable<(Vec A, Vec B)>? crosswalks = null, bool water = false)
    {
        static PointF At(double x, double y) => new((float)x, (float)y);
        background = water ? Color.FromArgb(0x3D, 0x58, 0x6A) : Nothing;
        this.shapes = [.. (shapes ?? []).Select(s => (s, RectangleF.FromLTRB(s.Corners.Min(c => c.X), s.Corners.Min(c => c.Y), s.Corners.Max(c => c.X), s.Corners.Max(c => c.Y))))];
        static Color Of(Streets.Line l) => l.A.Cost >= 4 && l.B.Cost >= 4 ? Highway : l.A.Cost > 1 && l.B.Cost > 1 ? Alley : Street;
        // Bridges over what is under them.
        roads = [.. streets.Lines.OrderBy(l => Of(l) != Alley).ThenBy(l => Math.Max(l.A.Z, l.B.Z))
            .Select(l => (At(l.A.X, l.A.Y), At(l.B.X, l.B.Y), (float)Math.Min(l.A.HalfWidth, l.B.HalfWidth) * 2, Of(l)))];
        this.crosswalks = [.. (crosswalks ?? []).Select(c => (At(c.A.X, c.A.Y), At(c.B.X, c.B.Y)))];
    }

    /// A PNG of so many points a side, with north at the top. x, y: the south-west corner.
    public byte[] Draw(double x, double y, double side, int points)
    {
        const float Beside = 60; // metres of land that a road surely has around it
        float scale = (float)(points / side);
        var view = new RectangleF((float)x, (float)y, (float)side, (float)side);
        using var bitmap = new Bitmap(points, points, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            PointF On(PointF p) => new((p.X - view.X) * scale, points - (p.Y - view.Y) * scale);
            using var line = new Pen(Color.Black) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            void Stroke(PointF a, PointF b, float width, Color colour)
            {
                (line.Width, line.Color) = (width, colour);
                g.DrawLine(line, On(a), On(b));
            }

            var here = roads.Where(r => Touches(r.A, r.B, Beside + r.Width)).ToList();
            foreach (var r in here) Stroke(r.A, r.B, (r.Width + 2 * Beside) * scale, Land);
            foreach (var (shape, box) in shapes)
            {
                if (!RectangleF.Inflate(box, 1, 1).IntersectsWith(view)) continue;
                var corners = Array.ConvertAll(shape.Corners, On);
                using var fill = new SolidBrush(shape.Colour);
                g.FillPolygon(fill, corners);
                if (!shape.Outline || scale < 0.4f) continue;
                using var outline = new Pen(Color.FromArgb(90, 40, 45, 55), Math.Max(1, 0.4f * scale));
                g.DrawPolygon(outline, corners);
            }
            // Far out, a road would be too thin to see.
            float Wide(float width) => Math.Max(width * scale, 1.6f);
            foreach (var r in here) Stroke(r.A, r.B, Wide(r.Width) + Math.Max(1.2f, 1.2f * scale), Edge);
            foreach (var r in here) Stroke(r.A, r.B, Wide(r.Width), r.Colour);
            if (scale >= 0.8f)
                foreach (var (a, b) in crosswalks)
                    if (Touches(a, b, 5)) Stroke(a, b, 2 * scale, Crosswalk);
        }
        using var file = new MemoryStream();
        bitmap.Save(file, ImageFormat.Png);
        return file.ToArray();

        bool Touches(PointF a, PointF b, float around) => Math.Max(a.X, b.X) + around >= view.Left && Math.Min(a.X, b.X) - around <= view.Right
            && Math.Max(a.Y, b.Y) + around >= view.Top && Math.Min(a.Y, b.Y) - around <= view.Bottom;
    }
}

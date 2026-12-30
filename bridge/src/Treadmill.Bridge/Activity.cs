using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Treadmill.Bridge;

/// Places the game map on the globe the way GTBikeV does.
public sealed class GeoMap
{
    // Worked out from GTBikeV's own activity files: a spot near Niue, in the Pacific.
    public const double DefaultLat = -19.10637, DefaultLong = -169.87095;
    const double MetresPerDegree = 111320;
    readonly double lat, lon, longScale;

    public GeoMap(double lat, double lon)
    {
        this.lat = lat;
        this.lon = lon;
        longScale = MetresPerDegree * Math.Cos(lat * Math.PI / 180);
    }

    public (double Lat, double Long) At(double x, double y) => (lat + y / MetresPerDegree, lon + x / longScale);
}

/// Records a run and writes it as a FIT or TCX activity. Distance, speed, calories and total ascent are the treadmill's;
/// the altitude is the game's.
public sealed class ActivityRecorder
{
    sealed class Lap
    {
        public DateTime Start, End;
        public double Timer, Metres, MaxSpeed;
        public double? Kcal, Climb; // null if unknown
        public readonly List<List<TcxPoint>> Tracks = new(); // a new one after each stop
    }

    readonly GeoMap map;
    readonly DateTime start;
    readonly FitWriter body = new();
    readonly List<Lap> laps = new();
    Lap lap;
    DateTime now, nextRecord;
    bool moving, newTrack;
    double timer, metres, maxSpeed;
    double? kcal, climb;

    public ActivityRecorder(DateTime utc, GeoMap map)
    {
        this.map = map;
        start = now = nextRecord = utc;
        lap = new Lap { Start = utc };
        body.Write(FitWriter.FileId, 4, 255, 1, 1, FitWriter.Time(utc)); // activity, "development" maker
    }

    public double MovingSeconds => timer;

    public void Update(DateTime utc, double elapsed, bool isMoving, double totalMetres, double mps, double x, double y, double z, double gradePct, double? totalKcal = null, double? totalClimb = null)
    {
        now = utc;
        if (isMoving != moving)
        {
            moving = isMoving;
            newTrack = true;
            body.Write(FitWriter.Event, FitWriter.Time(utc), 0, moving ? 0 : 4); // timer: start or stop
        }
        lap.Metres += totalMetres - metres;
        metres = totalMetres;
        if (totalKcal is { } total)
        {
            lap.Kcal = (lap.Kcal ?? 0) + total - (kcal ?? 0);
            kcal = total;
        }
        if (totalClimb is { } climbed)
        {
            lap.Climb = (lap.Climb ?? 0) + climbed - (climb ?? 0);
            climb = climbed;
        }
        if (!moving) return;
        timer += elapsed;
        lap.Timer += elapsed;
        maxSpeed = Math.Max(maxSpeed, mps);
        lap.MaxSpeed = Math.Max(lap.MaxSpeed, mps);
        if (utc < nextRecord) return;
        nextRecord = utc.AddSeconds(1);
        var (lat, lon) = map.At(x, y);
        body.Write(FitWriter.Record, FitWriter.Time(utc), FitWriter.Angle(lat), FitWriter.Angle(lon),
            Scale(z, 5, 500, 0, 65534), Scale(metres, 100, 0, 0, uint.MaxValue - 1), Scale(mps, 1000, 0, 0, 65534),
            Scale(gradePct, 100, 0, -32000, 32000));
        if (newTrack || lap.Tracks.Count == 0) lap.Tracks.Add(new());
        newTrack = false;
        lap.Tracks[lap.Tracks.Count - 1].Add(new TcxPoint(utc, lat, lon, z, metres, mps));
    }

    public void EndLap()
    {
        lap.End = now;
        laps.Add(lap);
        lap = new Lap { Start = now };
    }

    /// The whole file so far. Recording can carry on afterwards.
    public byte[] ToFit()
    {
        var file = body.Copy();
        long time = FitWriter.Time(now);
        if (moving) file.Write(FitWriter.Event, time, 0, 4);
        var all = AllLaps();
        for (int i = 0; i < all.Count; i++)
        {
            var l = all[i];
            file.Write(FitWriter.LapMessage, i, FitWriter.Time(l.End), 9, 1, FitWriter.Time(l.Start),
                Scale((l.End - l.Start).TotalSeconds, 1000), Scale(l.Timer, 1000), Scale(l.Metres, 100), Whole(l.Kcal), Whole(l.Climb), 1, 58);
        }
        double elapsed = (now - start).TotalSeconds;
        file.Write(FitWriter.Session, 0, time, 8, 1, FitWriter.Time(start), 1, 58, Scale(elapsed, 1000), Scale(timer, 1000),
            Scale(metres, 100), Whole(kcal), Whole(climb), Scale(timer > 0 ? metres / timer : 0, 1000, 0, 0, 65534), Scale(maxSpeed, 1000, 0, 0, 65534), 0, all.Count, 0);
        file.Write(FitWriter.Activity, time, Scale(timer, 1000), 1, 0, 26, 1, time + (long)TimeZoneInfo.Local.GetUtcOffset(now).TotalSeconds);
        return file.ToFile();
    }

    /// The laps so far, with the current one unless nothing has happened in it.
    List<Lap> AllLaps()
    {
        var all = new List<Lap>(laps);
        if (lap.Timer > 0 || all.Count == 0)
        {
            lap.End = now;
            all.Add(lap);
        }
        return all;
    }

    /// The whole session so far in Garmin's Training Center format, version 2.
    public byte[] ToTcx()
    {
        XNamespace tcx = "http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2", extension = "http://www.garmin.com/xmlschemas/ActivityExtension/v2";
        static string Time(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        static double Round(double value, int digits) => Math.Round(value, digits);

        // The schema fixes the order of the elements and requires calories, so they are 0 if unknown.
        var document = new XDocument(new XElement(tcx + "TrainingCenterDatabase",
            new XElement(tcx + "Activities", new XElement(tcx + "Activity", new XAttribute("Sport", "Running"),
                new XElement(tcx + "Id", Time(start)),
                AllLaps().Select(l => new XElement(tcx + "Lap", new XAttribute("StartTime", Time(l.Start)),
                    new XElement(tcx + "TotalTimeSeconds", Round(l.Timer, 2)),
                    new XElement(tcx + "DistanceMeters", Round(l.Metres, 2)),
                    new XElement(tcx + "MaximumSpeed", Round(l.MaxSpeed, 3)),
                    new XElement(tcx + "Calories", Scale(l.Kcal ?? 0, 1, 0, 0, 65534)),
                    new XElement(tcx + "Intensity", "Active"),
                    new XElement(tcx + "TriggerMethod", "Manual"),
                    l.Tracks.Select(track => new XElement(tcx + "Track", track.Select(p => new XElement(tcx + "Trackpoint",
                        new XElement(tcx + "Time", Time(p.Time)),
                        new XElement(tcx + "Position",
                            new XElement(tcx + "LatitudeDegrees", Round(p.Lat, 7)),
                            new XElement(tcx + "LongitudeDegrees", Round(p.Long, 7))),
                        new XElement(tcx + "AltitudeMeters", Round(p.Altitude, 1)),
                        new XElement(tcx + "DistanceMeters", Round(p.Metres, 2)),
                        new XElement(tcx + "Extensions", new XElement(extension + "TPX", new XElement(extension + "Speed", Round(p.Speed, 3))))))))))))));
        using var file = new MemoryStream();
        using (var writer = new StreamWriter(file, new UTF8Encoding(false))) document.Save(writer); // some importers stumble over a byte order mark
        return file.ToArray();
    }

    /// 65535 is how FIT says that a value is missing.
    static long Whole(double? value) => value is { } known ? Scale(known, 1, 0, 0, 65534) : 65535;

    static long Scale(double value, double scale, double offset = 0, long min = 0, long max = uint.MaxValue - 1) =>
        (long)Math.Max(min, Math.Min(max, Math.Round((value + offset) * scale)));
}

public readonly struct TcxPoint
{
    public TcxPoint(DateTime time, double lat, double lon, double altitude, double metres, double speed) =>
        (Time, Lat, Long, Altitude, Metres, Speed) = (time, lat, lon, altitude, metres, speed);
    public DateTime Time { get; }
    public double Lat { get; }
    public double Long { get; }
    public double Altitude { get; }
    public double Metres { get; }
    public double Speed { get; }
}

/// Encodes the few FIT messages a run needs.
public sealed class FitWriter
{
    public sealed class Message
    {
        public readonly byte Local;
        public readonly ushort Global;
        public readonly (byte Field, byte Type)[] Fields;
        public Message(byte local, ushort global, params (byte, byte)[] fields) { Local = local; Global = global; Fields = fields; }
    }

    // FIT base types. The size follows from the type.
    const byte Enum = 0x00, S16 = 0x83, U16 = 0x84, S32 = 0x85, U32 = 0x86, U32Z = 0x8C;

    public static readonly Message FileId = new(0, 0, (0, Enum), (1, U16), (2, U16), (3, U32Z), (4, U32));
    /// time, event, event type
    public static readonly Message Event = new(1, 21, (253, U32), (0, Enum), (1, Enum));
    /// time, lat, long, altitude, distance, speed, grade
    public static readonly Message Record = new(2, 20, (253, U32), (0, S32), (1, S32), (2, U16), (5, U32), (6, U16), (9, S16));
    /// index, time, event, event type, start, elapsed, timer, distance, calories, ascent, sport, sub sport
    public static readonly Message LapMessage = new(3, 19, (254, U16), (253, U32), (0, Enum), (1, Enum), (2, U32), (7, U32), (8, U32), (9, U32), (11, U16), (21, U16), (25, Enum), (39, Enum));
    /// index, time, event, event type, start, sport, sub sport, elapsed, timer, distance, calories, ascent, average speed, top speed, first lap, laps, trigger
    public static readonly Message Session = new(4, 18, (254, U16), (253, U32), (0, Enum), (1, Enum), (2, U32), (5, Enum), (6, Enum), (7, U32), (8, U32), (9, U32), (11, U16), (22, U16), (14, U16), (15, U16), (25, U16), (26, U16), (28, Enum));
    /// time, timer, sessions, type, event, event type, local time
    public static readonly Message Activity = new(5, 34, (253, U32), (0, U32), (1, U16), (2, Enum), (3, Enum), (4, Enum), (5, U32));

    static readonly DateTime Epoch = new(1989, 12, 31, 0, 0, 0, DateTimeKind.Utc);
    readonly MemoryStream data = new();
    readonly HashSet<byte> defined = new();

    public static long Time(DateTime utc) => (long)(utc - Epoch).TotalSeconds;
    public static long Angle(double degrees) => (long)Math.Round(degrees * (1L << 31) / 180);

    static int Size(byte type) => type == Enum ? 1 : type is S16 or U16 ? 2 : 4;

    public void Write(Message m, params long[] values)
    {
        if (values.Length != m.Fields.Length) throw new ArgumentException("wrong number of values");
        if (defined.Add(m.Local))
        {
            Put(0x40 | m.Local, 1);
            Put(0, 2); // reserved, little-endian
            Put(m.Global, 2);
            Put(m.Fields.Length, 1);
            foreach (var (field, type) in m.Fields) { Put(field, 1); Put(Size(type), 1); Put(type, 1); }
        }
        Put(m.Local, 1);
        for (int i = 0; i < values.Length; i++) Put(values[i], Size(m.Fields[i].Type));
    }

    void Put(long value, int bytes)
    {
        for (int i = 0; i < bytes; i++) data.WriteByte((byte)(value >> (8 * i)));
    }

    public FitWriter Copy()
    {
        var copy = new FitWriter();
        data.WriteTo(copy.data);
        copy.defined.UnionWith(defined);
        return copy;
    }

    public byte[] ToFile()
    {
        var header = new FitWriter();
        header.Put(14, 1);
        header.Put(0x20, 1);
        header.Put(2132, 2);
        header.Put(data.Length, 4);
        header.data.Write(Encoding.ASCII.GetBytes(".FIT"), 0, 4);
        header.Put(Crc(header.data.ToArray()), 2);
        data.WriteTo(header.data);
        header.Put(Crc(header.data.ToArray()), 2);
        return header.data.ToArray();
    }

    static readonly ushort[] CrcTable = {
        0x0000, 0xCC01, 0xD801, 0x1400, 0xF001, 0x3C00, 0x2800, 0xE401,
        0xA001, 0x6C00, 0x7800, 0xB401, 0x5000, 0x9C01, 0x8801, 0x4400 };

    static ushort Crc(byte[] bytes)
    {
        ushort crc = 0;
        foreach (byte b in bytes)
        {
            crc = (ushort)((crc >> 4) ^ CrcTable[crc & 0xF] ^ CrcTable[b & 0xF]);
            crc = (ushort)((crc >> 4) ^ CrcTable[crc & 0xF] ^ CrcTable[b >> 4]);
        }
        return crc;
    }
}

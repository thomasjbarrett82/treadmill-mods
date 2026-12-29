using System;
using System.Collections.Generic;

namespace IFit.Ftms
{
    public static class FtmsUuids
    {
        public static readonly Guid Service = FromShort(0x1826);
        public static readonly Guid FitnessMachineFeature = FromShort(0x2ACC);
        public static readonly Guid TreadmillData = FromShort(0x2ACD);
        public static readonly Guid TrainingStatus = FromShort(0x2AD3);
        public static readonly Guid SupportedSpeedRange = FromShort(0x2AD4);
        public static readonly Guid SupportedInclineRange = FromShort(0x2AD5);
        public static readonly Guid ControlPoint = FromShort(0x2AD9);
        public static readonly Guid FitnessMachineStatus = FromShort(0x2ADA);

        private static Guid FromShort(int uuid) => new Guid($"0000{uuid:x4}-0000-1000-8000-00805f9b34fb");
    }

    /// <summary>Control Point opcodes the relay supports.</summary>
    public enum ControlPointOpcode : byte
    {
        RequestControl = 0x00,
        SetTargetSpeed = 0x02,
        SetTargetIncline = 0x03,
        StartOrResume = 0x07,
        StopOrPause = 0x08,
        ResponseCode = 0x80,
    }

    public enum ControlPointResult : byte
    {
        Success = 0x01,
        OpCodeNotSupported = 0x02,
        InvalidParameter = 0x03,
        OperationFailed = 0x04,
    }

    public enum FitnessMachineStatus : byte
    {
        StoppedOrPaused = 0x02,
        StoppedBySafetyKey = 0x03,
        StartedOrResumed = 0x04,
        TargetSpeedChanged = 0x05,
        TargetInclineChanged = 0x06,
    }

    public enum TrainingStatus : byte
    {
        Other = 0x00,
        Idle = 0x01,
        WarmingUp = 0x02,
        LowIntensityInterval = 0x03,
        HighIntensityInterval = 0x04,
        RecoveryInterval = 0x05,
        Isometric = 0x06,
        HeartRateControl = 0x07,
        FitnessTest = 0x08,
        CoolDown = 0x0B,
        WattControl = 0x0C,
        ManualMode = 0x0D,
        PreWorkout = 0x0E,
        PostWorkout = 0x0F,
    }

    /// <summary>Speed and incline limits reported to FTMS clients.</summary>
    public sealed class FtmsRanges
    {
        /// <exception cref="ArgumentException">A minimum is above its maximum, or a value is out of range.</exception>
        public FtmsRanges(
            double minKph = 0, double maxKph = 0, double minIncline = 0, double maxIncline = 0,
            double speedIncrement = 0.1, double inclineIncrement = 0.5)
        {
            if (minKph < 0)
                throw new ArgumentException($"Minimum speed ({minKph}) is negative");
            if (minKph > maxKph)
                throw new ArgumentException($"Minimum speed ({minKph}) is above the maximum ({maxKph})");
            if (minIncline > maxIncline)
                throw new ArgumentException($"Minimum incline ({minIncline}) is above the maximum ({maxIncline})");
            if (speedIncrement <= 0 || inclineIncrement <= 0)
                throw new ArgumentException("Increments must be positive");

            MinKph = minKph;
            MaxKph = maxKph;
            MinIncline = minIncline;
            MaxIncline = maxIncline;
            SpeedIncrement = speedIncrement;
            InclineIncrement = inclineIncrement;
        }

        public double MinKph { get; }
        public double MaxKph { get; }
        public double MinIncline { get; }
        public double MaxIncline { get; }
        public double SpeedIncrement { get; }
        public double InclineIncrement { get; }
    }

    /// <summary>Encodes the values of the FTMS characteristics.</summary>
    public static class FtmsEncoding
    {
        private const int FlagDistance = 1 << 2;
        private const int FlagIncline = 1 << 3;
        private const int FlagHeartRate = 1 << 8;

        public static byte[] FitnessMachineFeature(
            bool inclination = true, bool totalDistance = true, bool heartRate = true,
            bool speedTarget = true, bool inclineTarget = true)
        {
            var features = (totalDistance ? 1 << 2 : 0) | (inclination ? 1 << 3 : 0) | (heartRate ? 1 << 10 : 0);
            var targets = (speedTarget ? 1 << 0 : 0) | (inclineTarget ? 1 << 1 : 0);
            return new Writer().Add(features, 4).Add(targets, 4).ToArray();
        }

        /// <summary>Speeds in units of 0.01 km/h.</summary>
        public static byte[] SupportedSpeedRange(FtmsRanges ranges) => new Writer()
            .Add(Scale(ranges.MinKph, 100, 0, ushort.MaxValue), 2)
            .Add(Scale(ranges.MaxKph, 100, 0, ushort.MaxValue), 2)
            .Add(Scale(ranges.SpeedIncrement, 100, 1, ushort.MaxValue), 2)
            .ToArray();

        /// <summary>Inclines in units of 0.1%.</summary>
        public static byte[] SupportedInclineRange(FtmsRanges ranges) => new Writer()
            .Add(Scale(ranges.MinIncline, 10, short.MinValue, short.MaxValue), 2)
            .Add(Scale(ranges.MaxIncline, 10, short.MinValue, short.MaxValue), 2)
            .Add(Scale(ranges.InclineIncrement, 10, 1, ushort.MaxValue), 2)
            .ToArray();

        /// <summary>Encodes treadmill data. Values that are null are left out, except for the speed, which is mandatory.</summary>
        public static byte[] TreadmillData(double? speedKph, double? inclinePercent, double? distanceMeters, int? heartRate)
        {
            var flags = (distanceMeters.HasValue ? FlagDistance : 0)
                | (inclinePercent.HasValue ? FlagIncline : 0)
                | (heartRate.HasValue ? FlagHeartRate : 0);

            // The specification fixes the order of the fields.
            var writer = new Writer().Add(flags, 2);
            writer.Add(speedKph.HasValue ? Scale(speedKph.Value, 100, 0, ushort.MaxValue) : ushort.MaxValue, 2);
            if (distanceMeters.HasValue)
                writer.Add(Scale(distanceMeters.Value, 1, 0, 0xFFFFFF), 3);
            if (inclinePercent.HasValue)
            {
                // The ramp angle must be present whenever the inclination is.
                writer.Add(Scale(inclinePercent.Value, 10, short.MinValue, short.MaxValue), 2);
                writer.Add(Scale(ToDegrees(inclinePercent.Value), 10, short.MinValue, short.MaxValue), 2);
            }

            if (heartRate.HasValue)
                writer.Add(Math.Max(0, Math.Min(heartRate.Value, byte.MaxValue)), 1);
            return writer.ToArray();
        }

        public static byte[] ControlPointResponse(byte requestOpcode, ControlPointResult result) =>
            new[] { (byte)ControlPointOpcode.ResponseCode, requestOpcode, (byte)result };

        public static byte[] StatusStarted() => new[] { (byte)Ftms.FitnessMachineStatus.StartedOrResumed };

        public static byte[] StatusStopped(bool isPause) =>
            new[] { (byte)Ftms.FitnessMachineStatus.StoppedOrPaused, isPause ? (byte)2 : (byte)1 };

        public static byte[] StatusSafetyKey() => new[] { (byte)Ftms.FitnessMachineStatus.StoppedBySafetyKey };

        public static byte[] StatusTargetSpeedChanged(double kph) => new Writer()
            .Add((int)Ftms.FitnessMachineStatus.TargetSpeedChanged, 1)
            .Add(Scale(kph, 100, 0, ushort.MaxValue), 2)
            .ToArray();

        public static byte[] StatusTargetInclineChanged(double percent) => new Writer()
            .Add((int)Ftms.FitnessMachineStatus.TargetInclineChanged, 1)
            .Add(Scale(ToDegrees(percent), 10, short.MinValue, short.MaxValue), 2)
            .ToArray();

        /// <summary>The first byte is the flags: there is no status string.</summary>
        public static byte[] TrainingStatusValue(TrainingStatus status) => new byte[] { 0, (byte)status };

        private static double ToDegrees(double percent) => Math.Atan(percent / 100) * (180 / Math.PI);

        private static int Scale(double value, double scale, int min, int max) =>
            (int)Math.Max(min, Math.Min(Math.Round(value * scale), max));

        /// <summary>Writes little-endian integers.</summary>
        private sealed class Writer
        {
            private readonly List<byte> _bytes = new List<byte>();

            public Writer Add(int value, int size)
            {
                for (var i = 0; i < size; i++)
                    _bytes.Add((byte)(value >> (8 * i)));
                return this;
            }

            public byte[] ToArray() => _bytes.ToArray();
        }
    }
}

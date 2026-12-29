using System;
using System.Globalization;

namespace IFit.Protocol
{
    /// <summary>Heart rate reading.</summary>
    public sealed class PulseReading
    {
        public PulseReading(byte pulse, byte average = 0, byte count = 0, PulseSource source = PulseSource.No)
        {
            Pulse = pulse;
            Average = average;
            Count = count;
            Source = source;
        }

        public byte Pulse { get; }
        public byte Average { get; }
        public byte Count { get; }
        public PulseSource Source { get; }

        public override string ToString() => $"pulse={Pulse}, average={Average}, count={Count}, source={Source}";
    }

    /// <summary>
    /// Encodes and decodes the value of a characteristic. Decoded values are <see cref="long"/>,
    /// <see cref="double"/>, <see cref="bool"/>, <see cref="PulseReading"/> or a hex <see cref="string"/>.
    /// </summary>
    public abstract class ValueConverter
    {
        /// <summary>Unsigned little-endian integers.</summary>
        public static readonly ValueConverter UInt8 = new IntegerConverter(1);
        public static readonly ValueConverter UInt16 = new IntegerConverter(2);
        public static readonly ValueConverter UInt32 = new IntegerConverter(4);
        /// <summary>16-bit value with two decimal places.</summary>
        public static readonly ValueConverter Hundredths = new ScaledConverter(2, 100.0);
        public static readonly ValueConverter Calories = new ScaledConverter(4, 100000000 / 1024.0);
        public static readonly ValueConverter Boolean = new BooleanConverter();
        public static readonly ValueConverter Pulse = new PulseConverter();
        public static readonly ValueConverter Hex3 = new HexConverter(3);
        public static readonly ValueConverter Hex14 = new HexConverter(14);
        public static readonly ValueConverter Hex45 = new HexConverter(45);

        private ValueConverter(int size) => Size = size;

        /// <summary>Encoded size in bytes.</summary>
        public int Size { get; }

        public abstract object Decode(byte[] buffer, int offset);

        /// <exception cref="ArgumentException">The value cannot be represented by this converter.</exception>
        public abstract void Encode(byte[] buffer, int offset, object value);

        private static long ReadUnsigned(byte[] buffer, int offset, int size)
        {
            long result = 0;
            for (var i = size - 1; i >= 0; i--)
                result = (result << 8) | buffer[offset + i];
            return result;
        }

        private static void WriteUnsigned(byte[] buffer, int offset, int size, double number, object original)
        {
            // The negated form also rejects NaN.
            if (!(number >= 0 && number < Math.Pow(256, size)))
                throw new ArgumentException($"Value {Convert.ToString(original, CultureInfo.InvariantCulture)} is out of range");

            var raw = (long)number;
            for (var i = 0; i < size; i++)
                buffer[offset + i] = (byte)(raw >> (8 * i));
        }

        private static double ToNumber(object value)
        {
            try
            {
                return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
            catch (Exception e) when (e is FormatException || e is InvalidCastException || e is OverflowException)
            {
                throw new ArgumentException($"'{value}' is not a valid number", e);
            }
        }

        private sealed class IntegerConverter : ValueConverter
        {
            public IntegerConverter(int size) : base(size) { }

            public override object Decode(byte[] buffer, int offset) => ReadUnsigned(buffer, offset, Size);

            public override void Encode(byte[] buffer, int offset, object value) =>
                WriteUnsigned(buffer, offset, Size, Math.Truncate(ToNumber(value)), value);
        }

        private sealed class ScaledConverter : ValueConverter
        {
            private readonly double _scale;

            public ScaledConverter(int size, double scale) : base(size) => _scale = scale;

            public override object Decode(byte[] buffer, int offset) => ReadUnsigned(buffer, offset, Size) / _scale;

            // Rounds rather than truncates: 5.1 * 100 is 509.99..., which must not be sent as 5.09.
            public override void Encode(byte[] buffer, int offset, object value) =>
                WriteUnsigned(buffer, offset, Size, Math.Round(ToNumber(value) * _scale), value);
        }

        private sealed class BooleanConverter : ValueConverter
        {
            public BooleanConverter() : base(1) { }

            public override object Decode(byte[] buffer, int offset) => buffer[offset] == 1;

            public override void Encode(byte[] buffer, int offset, object value)
            {
                if (!(value is string text) || !bool.TryParse(text, out var flag))
                    flag = ToNumber(value) != 0;
                buffer[offset] = flag ? (byte)1 : (byte)0;
            }
        }

        private sealed class PulseConverter : ValueConverter
        {
            public PulseConverter() : base(4) { }

            public override object Decode(byte[] buffer, int offset) =>
                new PulseReading(buffer[offset], buffer[offset + 1], buffer[offset + 2], (PulseSource)buffer[offset + 3]);

            public override void Encode(byte[] buffer, int offset, object value)
            {
                if (!(value is PulseReading reading))
                    throw new ArgumentException($"Pulse must be written as a {nameof(PulseReading)}");

                // The equipment only uses the pulse and its source.
                buffer[offset] = reading.Pulse;
                buffer[offset + 1] = 0;
                buffer[offset + 2] = 0;
                buffer[offset + 3] = (byte)reading.Source;
            }
        }

        private sealed class HexConverter : ValueConverter
        {
            public HexConverter(int size) : base(size) { }

            public override object Decode(byte[] buffer, int offset) => Hex.Encode(buffer, offset, Size);

            public override void Encode(byte[] buffer, int offset, object value)
            {
                var data = Hex.Decode(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                if (data.Length != Size)
                    throw new ArgumentException($"Expected {Size} bytes of hex but got {data.Length}");
                data.CopyTo(buffer, offset);
            }
        }
    }
}

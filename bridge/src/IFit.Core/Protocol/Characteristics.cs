using System;
using System.Collections.Generic;
using System.Linq;

namespace IFit.Protocol
{
    /// <summary>A value exposed by the equipment, and how it is encoded.</summary>
    public sealed class CharacteristicDefinition
    {
        public CharacteristicDefinition(string name, int id, bool readOnly, ValueConverter? converter)
        {
            Name = name;
            Id = id;
            ReadOnly = readOnly;
            Converter = converter;
        }

        public string Name { get; }
        public int Id { get; }
        public bool ReadOnly { get; }

        /// <summary>Null when the encoding, and therefore the size, is unknown.</summary>
        public ValueConverter? Converter { get; }
    }

    /// <summary>The characteristics known to the library.</summary>
    public static class Characteristics
    {
        public static IReadOnlyList<CharacteristicDefinition> All { get; } = new[]
        {
            new CharacteristicDefinition("Kph", 0, false, ValueConverter.Hundredths),
            new CharacteristicDefinition("Incline", 1, false, ValueConverter.Hundredths),
            new CharacteristicDefinition("CurrentDistance", 4, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Distance", 6, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Volume", 9, false, ValueConverter.UInt8),
            new CharacteristicDefinition("Pulse", 10, false, ValueConverter.Pulse),
            new CharacteristicDefinition("UpTime", 11, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Mode", 12, false, ValueConverter.UInt8),
            new CharacteristicDefinition("Calories", 13, true, ValueConverter.Calories),
            new CharacteristicDefinition("CurrentKph", 16, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("CurrentIncline", 17, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("CurrentTime", 20, true, ValueConverter.UInt32),
            new CharacteristicDefinition("CurrentCalories", 21, true, ValueConverter.Calories),
            new CharacteristicDefinition("MaxIncline", 27, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("MinIncline", 28, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("MaxKph", 30, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("MinKph", 31, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("Metric", 36, false, ValueConverter.Boolean),
            new CharacteristicDefinition("MaxPulse", 49, true, ValueConverter.UInt8),
            new CharacteristicDefinition("WarmupCountdown", 45, true, ValueConverter.UInt16),
            new CharacteristicDefinition("MaxKphSession", 51, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("AvgInclineSession", 52, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("MaxInclineSession", 53, true, ValueConverter.Hundredths),
            new CharacteristicDefinition("TotalTime", 70, true, ValueConverter.UInt32),
            new CharacteristicDefinition("EffortLevel", 72, true, ValueConverter.UInt16),
            new CharacteristicDefinition("PausedTime", 103, true, ValueConverter.UInt32),
            new CharacteristicDefinition("X1", 34, false, ValueConverter.UInt16),
            new CharacteristicDefinition("X2", 35, false, ValueConverter.UInt16),
            new CharacteristicDefinition("X3", 43, false, ValueConverter.Hundredths),
            new CharacteristicDefinition("X4", 46, false, ValueConverter.UInt16),
            new CharacteristicDefinition("X5", 69, false, ValueConverter.UInt32),
            new CharacteristicDefinition("X6", 71, false, ValueConverter.UInt16),
            new CharacteristicDefinition("X7", 100, false, ValueConverter.UInt8),
            // Meaning unknown; sizes inferred from device responses
            new CharacteristicDefinition("Unknown3", 3, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown7", 7, true, ValueConverter.Hex14),
            new CharacteristicDefinition("Unknown8", 8, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown14", 14, true, ValueConverter.Hex3),
            new CharacteristicDefinition("Unknown15", 15, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown19", 19, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown22", 22, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown23", 23, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown24", 24, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown25", 25, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown37", 37, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown38", 38, true, ValueConverter.Hex45),
            new CharacteristicDefinition("Unknown39", 39, true, ValueConverter.Hex45),
            new CharacteristicDefinition("Unknown40", 40, true, ValueConverter.Hex45),
            new CharacteristicDefinition("Unknown41", 41, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown44", 44, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown47", 47, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown48", 48, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown54", 54, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown55", 55, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown58", 58, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown59", 59, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown64", 64, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown65", 65, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown66", 66, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown73", 73, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown74", 74, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown75", 75, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown76", 76, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown83", 83, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown84", 84, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown85", 85, true, ValueConverter.UInt16),
            new CharacteristicDefinition("Unknown94", 94, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown95", 95, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown96", 96, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown97", 97, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown98", 98, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown102", 102, true, ValueConverter.UInt32),
            new CharacteristicDefinition("Unknown107", 107, true, ValueConverter.UInt8),
            new CharacteristicDefinition("Unknown108", 108, true, ValueConverter.UInt8),
        };

        public static IReadOnlyDictionary<string, CharacteristicDefinition> ByName { get; } =
            All.ToDictionary(c => c.Name, StringComparer.Ordinal);

        public static IReadOnlyDictionary<int, CharacteristicDefinition> ById { get; } =
            All.ToDictionary(c => c.Id);
    }

    /// <summary>Associates high-level capability ids with characteristic ids.</summary>
    public static class Capabilities
    {
        public static IReadOnlyDictionary<int, int> CharacteristicIdByCapabilityId { get; } = new Dictionary<int, int>
        {
            [65] = 0,  // Speed
            [66] = 1,  // Incline
            [70] = 10, // Pulse
            [71] = 7,  // Key
            [77] = 6,  // Distance
            [78] = 11, // Time
        };
    }
}

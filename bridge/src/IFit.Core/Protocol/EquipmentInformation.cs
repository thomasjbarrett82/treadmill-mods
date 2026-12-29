using System.Collections.Generic;

namespace IFit.Protocol
{
    /// <summary>What the connected equipment is and supports.</summary>
    public sealed class EquipmentInformation
    {
        public EquipmentInformation(
            SportsEquipment equipment, IReadOnlyDictionary<int, CharacteristicDefinition> characteristics)
        {
            Equipment = equipment;
            Characteristics = characteristics;
        }

        public SportsEquipment Equipment { get; }

        /// <summary>Supported characteristics by id.</summary>
        public IReadOnlyDictionary<int, CharacteristicDefinition> Characteristics { get; }

        public IReadOnlyList<int> SupportedCapabilities { get; internal set; } = new int[0];
        public IReadOnlyList<int> SupportedCommands { get; internal set; } = new int[0];

        /// <summary>Equipment limits and settings read when connecting, by characteristic name.</summary>
        public IReadOnlyDictionary<string, object> Values { get; internal set; } = new Dictionary<string, object>();

        public string? SerialNumber { get; internal set; }
        public string? FirmwareVersion { get; internal set; }
        public long? ReferenceNumber { get; internal set; }
    }

    /// <summary>A value to write to a characteristic.</summary>
    public sealed class WriteValue
    {
        public WriteValue(CharacteristicDefinition characteristic, object value)
        {
            Characteristic = characteristic;
            Value = value;
        }

        public CharacteristicDefinition Characteristic { get; }
        public object Value { get; }
    }
}

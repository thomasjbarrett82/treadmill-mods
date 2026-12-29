namespace IFit.Protocol
{
    public enum SportsEquipment : byte
    {
        General = 2,
        Treadmill = 4,
    }

    public enum PulseSource : byte
    {
        No = 0,
        Hand = 1,
        Unknown = 2,
        Unknown2 = 3,
        Ble = 4,
    }

    public enum Mode : byte
    {
        Unknown = 0,
        Idle = 1,
        /// <summary>Running/workout mode.</summary>
        Active = 2,
        Pause = 3,
        Summary = 4,
        Settings = 7,
        MissingSafetyKey = 8,
        /// <summary>Pre-workout state; changes to Active by itself after 5 minutes.</summary>
        Warmup = 10,
    }

    public enum Command : byte
    {
        WriteAndRead = 0x02,
        Calibrate = 0x06,
        SupportedCapabilities = 0x80,
        EquipmentInformation = 0x81,
        EquipmentReference = 0x82,
        EquipmentFirmware = 0x84,
        SupportedCommands = 0x88,
        Enable = 0x90,
        EquipmentSerial = 0x95,
    }

    /// <summary>Special values of the chunk index byte used in BLE message framing.</summary>
    public static class MessageIndex
    {
        public const byte Header = 0xFE;
        public const byte Eof = 0xFF;
    }
}

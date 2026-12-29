using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace IFit.Protocol
{
    /// <summary>Builds requests and parses responses of the iFit protocol.</summary>
    public static class IFitProtocol
    {
        public static readonly Guid ServiceUuid = new Guid("00001533-1412-efde-1523-785feabcd123");

        /// <summary>Characteristic the equipment sends responses on.</summary>
        public static readonly Guid RxUuid = new Guid("00001535-1412-efde-1523-785feabcd123");

        /// <summary>Characteristic requests are written to.</summary>
        public static readonly Guid TxUuid = new Guid("00001534-1412-efde-1523-785feabcd123");

        private const byte StatusOk = 2;
        private const int ResponsePayloadOffset = 8;

        public static byte[] BuildRequest(SportsEquipment equipment, Command command, byte[]? payload = null)
        {
            payload = payload ?? new byte[0];
            var length = payload.Length + 4;
            if (length + 4 > byte.MaxValue)
                throw new ArgumentException($"Payload of {payload.Length} bytes is too long");

            var request = new byte[length + 4];
            request[0] = 2;
            request[1] = 4;
            request[2] = 2;
            request[3] = (byte)length;
            request[4] = (byte)equipment;
            request[5] = (byte)length;
            request[6] = (byte)command;
            payload.CopyTo(request, 7);
            request[request.Length - 1] = Checksum(request);
            return request;
        }

        /// <summary>
        /// Builds the payload of <see cref="Command.WriteAndRead"/>: write bitmap, write values, read bitmap.
        /// Reads that the equipment does not support are left out.
        /// </summary>
        /// <exception cref="ArgumentException">A written characteristic is not supported, or its value is invalid.</exception>
        public static byte[] BuildWriteAndReadPayload(
            EquipmentInformation equipment,
            IEnumerable<WriteValue> writes,
            IEnumerable<CharacteristicDefinition> reads)
        {
            // Values must be ordered by characteristic id.
            var orderedWrites = writes.OrderBy(w => w.Characteristic.Id).ToList();
            var payload = new List<byte>(BuildBitmap(orderedWrites.Select(w => w.Characteristic.Id)));

            foreach (var write in orderedWrites)
            {
                var characteristic = write.Characteristic;

                // Leaving only the bitmap bit out would make the equipment apply this value to another characteristic.
                if (!equipment.Characteristics.ContainsKey(characteristic.Id))
                    throw new ArgumentException($"{characteristic.Name} is not supported by this equipment");
                if (characteristic.Converter == null)
                    throw new ArgumentException($"{characteristic.Name} cannot be written: its format is unknown");

                var encoded = new byte[characteristic.Converter.Size];
                characteristic.Converter.Encode(encoded, 0, write.Value);
                payload.AddRange(encoded);
            }

            payload.AddRange(BuildBitmap(reads.Select(r => r.Id).Where(equipment.Characteristics.ContainsKey)));
            return payload.ToArray();
        }

        /// <summary>Builds a length-prefixed bitmap with the bit of each id set.</summary>
        internal static byte[] BuildBitmap(IEnumerable<int> ids)
        {
            var list = ids.ToList();
            var length = list.Count == 0 ? 0 : (list.Max() / 8) + 1;
            var bitmap = new byte[length + 1];
            bitmap[0] = (byte)length;
            foreach (var id in list)
                bitmap[(id / 8) + 1] |= (byte)(1 << (id % 8));
            return bitmap;
        }

        /// <summary>Validates the response to a command and returns the equipment type it reports.</summary>
        public static byte ParseHeader(byte[] response, Command expectedCommand)
        {
            if (response.Length < ResponsePayloadOffset)
                throw new IFitProtocolException($"response of {response.Length} bytes is too short");
            if (response.Length != response[3] + 4)
                throw new IFitProtocolException($"buffer length is {response.Length} but header says {response[3] + 4} bytes");
            if (response[6] != (byte)expectedCommand)
                throw new IFitProtocolException($"expected command {(byte)expectedCommand} but got {response[6]}");
            if (response[7] != StatusOk)
                throw new CommandRejectedException(response[7]);
            return response[4];
        }

        /// <summary>Parses the characteristics supported by the equipment.</summary>
        public static IReadOnlyDictionary<int, CharacteristicDefinition> ParseEquipmentInformation(byte[] response)
        {
            const int start = 16;
            if (response.Length <= start || response.Length < start + 1 + response[start])
                throw new IFitProtocolException("equipment information response is too short");

            var result = new SortedDictionary<int, CharacteristicDefinition>();
            for (var id = 0; id < response[start] * 8; id++)
            {
                if ((response[start + 1 + (id / 8)] & (1 << (id % 8))) == 0)
                    continue;
                result[id] = Characteristics.ById.TryGetValue(id, out var known)
                    ? known
                    : new CharacteristicDefinition($"Unknown_{id}", id, true, null);
            }

            return result;
        }

        /// <summary>Parses a list of capability or command ids.</summary>
        public static IReadOnlyList<int> ParseFeatures(byte[] response)
        {
            if (response.Length < ResponsePayloadOffset + 1)
                return new int[0];

            // Some equipment announces more ids than it sends, so the checksum at the end must be left out explicitly.
            return response.Take(response.Length - 1)
                .Skip(ResponsePayloadOffset + 1)
                .Take(response[ResponsePayloadOffset])
                .Select(b => (int)b)
                .ToList();
        }

        /// <summary>
        /// Parses the values of a <see cref="Command.WriteAndRead"/> response, by characteristic name.
        /// A characteristic of unknown format is returned as raw bytes, and must be the only one read.
        /// </summary>
        public static IReadOnlyDictionary<string, object> ParseValues(
            EquipmentInformation equipment, byte[] response, IEnumerable<CharacteristicDefinition> reads)
        {
            var result = new Dictionary<string, object>();
            var position = ResponsePayloadOffset;
            var end = response.Length - 1; // Excludes the checksum
            var supported = reads.Where(r => equipment.Characteristics.ContainsKey(r.Id)).OrderBy(r => r.Id).ToList();

            foreach (var characteristic in supported)
            {
                var converter = characteristic.Converter;
                if (converter == null)
                {
                    if (supported.Count > 1)
                        throw new ArgumentException($"{characteristic.Name} has an unknown size, so it must be read on its own");
                    if (end > position)
                        result[characteristic.Name] = response.Skip(position).Take(end - position).ToArray();
                    break;
                }

                if (position + converter.Size > end)
                {
                    IFitTrace.Warn($"Response ends before the value of {characteristic.Name}");
                    break;
                }

                result[characteristic.Name] = converter.Decode(response, position);
                position += converter.Size;
            }

            return result;
        }

        public static string? ParseFirmware(byte[] response)
        {
            if (response.Length < 12)
                return null;
            var text = DecodeAscii(response.Skip(11).TakeWhile(b => b != 0 && b != 1));
            return text.Length > 0 ? text : null;
        }

        public static long? ParseReference(byte[] response) =>
            response.Length < 19 ? (long?)null : (long)ValueConverter.UInt32.Decode(response, 15);

        public static string? ParseSerial(byte[] response)
        {
            if (response.Length < 10 || response.Length < 9 + response[8])
                return null;
            var text = DecodeAscii(response.Skip(9).Take(response[8])).Trim();
            return text.Length > 0 ? text : null;
        }

        internal static void ValidateChecksum(byte[] response)
        {
            if (response.Length > 5 && Checksum(response) != response[response.Length - 1])
                throw new IFitProtocolException("checksum invalid");
        }

        /// <summary>Low byte of the sum of everything between the 4-byte prefix and the checksum.</summary>
        private static byte Checksum(byte[] message)
        {
            var sum = 0;
            for (var i = 4; i < message.Length - 1; i++)
                sum += message[i];
            return (byte)sum;
        }

        private static string DecodeAscii(IEnumerable<byte> bytes) =>
            Encoding.ASCII.GetString(bytes.Where(b => b < 0x80).ToArray());
    }
}

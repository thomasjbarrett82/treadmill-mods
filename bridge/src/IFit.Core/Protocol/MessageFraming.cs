using System;
using System.Collections.Generic;

namespace IFit.Protocol
{
    /// <summary>Splits requests into 20-byte BLE messages and reassembles responses.</summary>
    public static class MessageFraming
    {
        public const int MaxBytesPerMessage = 18;
        private const int MessageLength = 20;

        /// <summary>Returns the header message followed by the payload messages.</summary>
        public static IReadOnlyList<byte[]> Split(byte[] request)
        {
            if (request.Length == 0 || request.Length > byte.MaxValue)
                throw new ArgumentException($"Request length must be 1 to 255 bytes, not {request.Length}");

            var count = (request.Length + MaxBytesPerMessage - 1) / MaxBytesPerMessage;
            var messages = new List<byte[]>
            {
                new byte[] { MessageIndex.Header, 2, (byte)request.Length, (byte)(count + 1) },
            };

            for (var i = 0; i < count; i++)
            {
                var offset = i * MaxBytesPerMessage;
                var length = Math.Min(MaxBytesPerMessage, request.Length - offset);
                var message = new byte[MessageLength];
                message[0] = i == count - 1 ? MessageIndex.Eof : (byte)i;
                message[1] = (byte)length;
                Array.Copy(request, offset, message, 2, length);
                messages.Add(message);
            }

            return messages;
        }
    }

    /// <summary>Reassembles one response from its BLE messages.</summary>
    public sealed class ResponseAssembler
    {
        private byte[]? _buffer;
        private int _messageCount;

        /// <summary>Adds a message and returns the response if it is now complete, or null.</summary>
        /// <exception cref="IFitProtocolException">The message or the completed response is invalid.</exception>
        public byte[]? Add(byte[] message)
        {
            if (message.Length < 1)
                throw new IFitProtocolException("unexpected empty message");

            var index = message[0];
            if (index == MessageIndex.Header)
            {
                if (message.Length < 4)
                    throw new IFitProtocolException("unexpected message format - four bytes expected");
                _buffer = new byte[message[2]];
                _messageCount = message[3] - 1;
                return null;
            }

            if (_buffer == null || _buffer.Length == 0)
                throw new IFitProtocolException("response buffer not initialized");
            if (message.Length < 2)
                throw new IFitProtocolException("unexpected message format - two bytes expected");

            var isLast = index == MessageIndex.Eof;
            if (!isLast && index >= _messageCount)
                throw new IFitProtocolException($"index of message exceeds number of expected reads: {index}>={_messageCount}");

            var offset = (isLast ? _messageCount - 1 : index) * MessageFraming.MaxBytesPerMessage;
            var length = message[1];
            if (offset < 0 || offset + length > _buffer.Length || length + 2 > message.Length)
                throw new IFitProtocolException($"invalid message length {length} at offset {offset} of {_buffer.Length}");
            Array.Copy(message, 2, _buffer, offset, length);

            if (!isLast)
                return null;

            IFitProtocol.ValidateChecksum(_buffer);
            return _buffer;
        }
    }
}

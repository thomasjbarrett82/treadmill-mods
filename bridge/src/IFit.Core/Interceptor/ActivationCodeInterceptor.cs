using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IFit.Protocol;

namespace IFit.Interceptor
{
    /// <summary>
    /// Reassembles the requests that the manufacturer's app sends, captures the activation code from the
    /// <see cref="Command.Enable"/> one, and forwards them to the equipment.
    /// </summary>
    /// <remarks>
    /// This is only the proxy logic. Impersonating the equipment also requires advertising its manufacturer
    /// data together with the iFit service, which is not implemented on Windows.
    /// </remarks>
    public sealed class ActivationCodeInterceptor
    {
        private readonly Func<byte[], Task> _forward;
        private List<byte>? _request;
        private int _expectedLength;

        /// <param name="forward">Sends a complete request to the equipment.</param>
        public ActivationCodeInterceptor(Func<byte[], Task> forward) => _forward = forward;

        /// <summary>The captured code in hex; null until there is one.</summary>
        public string? ActivationCode { get; private set; }

        /// <summary>Handles a BLE message written by the app.</summary>
        public async Task HandleAppWriteAsync(byte[] message)
        {
            if (message.Length >= 4 && message[0] == MessageIndex.Header)
            {
                _expectedLength = message[2];
                _request = new List<byte>();
                return;
            }

            if (_request == null || message.Length < 2 || message.Length < message[1] + 2)
            {
                IFitTrace.Warn($"Discarding unexpected message from the app: {Hex.Encode(message)}");
                return;
            }

            _request.AddRange(message.Skip(2).Take(message[1]));
            if (message[0] != MessageIndex.Eof)
                return;

            var request = _request.ToArray();
            _request = null;

            // 7 header bytes, the payload and the checksum.
            if (request.Length != _expectedLength || request.Length < 8)
            {
                IFitTrace.Warn($"Discarding incomplete request from the app: {Hex.Encode(request)}");
                return;
            }

            if (request[6] == (byte)Command.Enable)
                ActivationCode = Hex.Encode(request, 7, request.Length - 8);

            await _forward(request).ConfigureAwait(false);
        }
    }
}

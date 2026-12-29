using System;
using System.Diagnostics;

namespace IFit
{
    /// <summary>Diagnostics for the library. Attach listeners to <see cref="Source"/> to receive them.</summary>
    public static class IFitTrace
    {
        public static TraceSource Source { get; } = new TraceSource("IFit", SourceLevels.Warning);

        internal static void Debug(string message) => Write(TraceEventType.Verbose, message);

        internal static void Info(string message) => Write(TraceEventType.Information, message);

        internal static void Warn(string message) => Write(TraceEventType.Warning, message);

        internal static void Error(string message, Exception? exception = null) =>
            Write(TraceEventType.Error, exception == null ? message : message + Environment.NewLine + exception);

        private static void Write(TraceEventType type, string message) => Source.TraceEvent(type, 0, message);
    }
}

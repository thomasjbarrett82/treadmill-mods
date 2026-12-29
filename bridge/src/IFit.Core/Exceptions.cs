using System;

namespace IFit
{
    /// <summary>Base class for errors reported by the iFit library.</summary>
    public class IFitException : Exception
    {
        public IFitException(string message, Exception? innerException = null) : base(message, innerException) { }
    }

    /// <summary>The equipment sent a response that is malformed or unexpected.</summary>
    public class IFitProtocolException : IFitException
    {
        public IFitProtocolException(string message) : base(message) { }
    }

    /// <summary>The equipment answered a command with a status other than OK.</summary>
    public sealed class CommandRejectedException : IFitProtocolException
    {
        public CommandRejectedException(byte status) : base($"response code not OK: {status}") => Status = status;

        public byte Status { get; }
    }

    /// <summary>The equipment did not accept the activation code.</summary>
    public sealed class ActivationException : IFitException
    {
        public ActivationException(string message, Exception? innerException = null) : base(message, innerException) { }
    }
}

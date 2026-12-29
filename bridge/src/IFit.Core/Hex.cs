using System;

namespace IFit
{
    internal static class Hex
    {
        public static string Encode(byte[] data) => Encode(data, 0, data.Length);

        public static string Encode(byte[] data, int offset, int count) =>
            Convert.ToHexStringLower(data, offset, count);

        public static byte[] Decode(string text)
        {
            try
            {
                return Convert.FromHexString(text.Trim());
            }
            catch (FormatException e)
            {
                throw new ArgumentException($"'{text}' is not a valid hex string", e);
            }
        }
    }
}

// Snowman Imprection - multiplayer
// Room code rules, shared by the in-game computer and the network.
// Codes: 3-10 characters, letters A-Z and numbers 0-9, not case sensitive.

using System.Text;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public static class RoomCodes
    {
        public const int MinLength = 3, MaxLength = 10;
        const string RandomChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O or 1/I mix-ups

        public static string Clean(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            var sb = new StringBuilder();
            foreach (char c in code.ToUpperInvariant())
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) sb.Append(c);
            return sb.ToString();
        }

        public static bool IsValid(string code)
        {
            code = Clean(code);
            return code.Length >= MinLength && code.Length <= MaxLength;
        }

        /// True if the key can be typed on the computer keyboard into a code.
        public static bool IsAllowedChar(char c)
        {
            c = char.ToUpperInvariant(c);
            return (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        }

        public static string Random(int length = 5)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < length; i++) sb.Append(RandomChars[UnityEngine.Random.Range(0, RandomChars.Length)]);
            return sb.ToString();
        }
    }
}

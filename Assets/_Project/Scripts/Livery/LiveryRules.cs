using System.Text;
using UnityEngine;

namespace PitLaneDreams.Livery
{
    /// <summary>Limits for player-customised liveries. Sized to fit the texture slots exported from ArtSource.</summary>
    public static class LiveryRules
    {
        /// <summary>Team / sponsor name on sidepods, wings and endplates. Up to 9 chars use the large font.</summary>
        public const int MaxNameLength = 12;
        /// <summary>Short team tag next to the cockpit and on crew suits.</summary>
        public const int MaxTagLength = 3;
        public const int MinNumber = 1;
        public const int MaxNumber = 99;
        public const int MaxStickers = 7;
        public const string AllowedChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .-";

        public static string SanitizeName(string value) => Sanitize(value, MaxNameLength);
        public static string SanitizeTag(string value) => Sanitize(value, MaxTagLength).Replace(" ", "");
        public static int ClampNumber(int number) => Mathf.Clamp(number, MinNumber, MaxNumber);

        static string Sanitize(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var sb = new StringBuilder(maxLength);
            bool lastSpace = true;
            foreach (char raw in value.ToUpperInvariant())
            {
                char ch = raw;
                if (AllowedChars.IndexOf(ch) < 0) continue;
                if (ch == ' ')
                {
                    if (lastSpace) continue;
                    lastSpace = true;
                }
                else lastSpace = false;
                sb.Append(ch);
                if (sb.Length == maxLength) break;
            }
            return sb.ToString().TrimEnd();
        }
    }
}

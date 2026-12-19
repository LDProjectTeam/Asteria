using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Asteria.Core.Helpers
{
    /// <summary>
    /// Normalizes a game title into a compact key used for deduplication and grouping.
    /// </summary>
    public static class GameTitleKey
    {
        // Never merge numbered parts, standalone prologues, remakes or remasters.
        private static readonly Regex SuffixRx =
            new(@"\b(campaign|complete\s*edition|gold\s*edition|goty|game\s*of\s*the\s*year)$",
                RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string Normalize(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return string.Empty;

            // Strip common game-mode/edition suffixes so near-duplicate titles group together.
            var stripped = SuffixRx.Replace(title.Trim(), string.Empty).Trim();
            return new string((stripped.Length == 0 ? title : stripped).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        }
    }
}

using System.Text;

namespace Game.Platform
{
    /// <summary>
    /// What a player name may contain. Applied when typing, and again on every machine that receives a name,
    /// because a name is shown inside rich text: a stray "&lt;" from a modified client must not become markup.
    /// </summary>
    public static class PlayerNameRules
    {
        public const int MaxLength = 12;

        public static bool IsAllowed(char c) =>
            char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.' || c == '\'';

        /// <summary>Allowed characters only, no leading or doubled spaces, at most <see cref="MaxLength"/>.</summary>
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var result = new StringBuilder(MaxLength);
            foreach (char c in name)
            {
                if (result.Length >= MaxLength) break;
                if (!IsAllowed(c)) continue;
                if (c == ' ' && (result.Length == 0 || result[result.Length - 1] == ' ')) continue;
                result.Append(c);
            }

            return result.ToString().TrimEnd();
        }
    }
}

using System.Text;

namespace LateNot.Notifications.Domain;

/// <summary>Splits long replies to fit Telegram's 4096-character limit.</summary>
public static class TelegramText
{
    /// <summary>Slightly under the limit, as a margin for how Telegram counts.</summary>
    public const int SafeLimit = 4000;

    /// <summary>Splits at paragraphs, then lines, then words, and only then mid-word. Drops only the whitespace at the breaks.</summary>
    public static IReadOnlyList<string> Split(string text, int limit = SafeLimit)
    {
        if (limit < 1) throw new ArgumentOutOfRangeException(nameof(limit));
        text = text.Trim();
        if (text.Length <= limit) return text.Length == 0 ? [] : [text];

        var parts = new List<string>();
        var current = new StringBuilder();

        void Flush()
        {
            if (current.Length > 0) parts.Add(current.ToString().Trim());
            current.Clear();
        }

        void Add(string piece, string separator)
        {
            if (current.Length > 0 && current.Length + separator.Length + piece.Length > limit) Flush();
            if (current.Length > 0) current.Append(separator);
            current.Append(piece);
        }

        foreach (var paragraph in text.Split("\n\n"))
        {
            if (string.IsNullOrWhiteSpace(paragraph)) continue;
            if (paragraph.Length <= limit) { Add(paragraph, "\n\n"); continue; }

            // Too long on its own: start a fresh part and cut by lines.
            Flush();
            foreach (var line in paragraph.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.Length <= limit) { Add(line, "\n"); continue; }

                Flush();
                foreach (var piece in CutLongLine(line, limit)) { Add(piece, "\n"); Flush(); }
            }
            Flush();
        }

        Flush();
        return parts;
    }

    /// <summary>Cuts a very long line at the last space within the limit, else at the limit.</summary>
    private static IEnumerable<string> CutLongLine(string line, int limit)
    {
        var rest = line;
        while (rest.Length > limit)
        {
            var cut = rest.LastIndexOf(' ', limit - 1);
            if (cut <= 0) cut = limit;
            yield return rest[..cut].TrimEnd();
            rest = rest[cut..].TrimStart();
        }
        if (rest.Length > 0) yield return rest;
    }
}

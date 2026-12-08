using System.Text;

namespace LateNot.Notifications.Domain;

/// <summary>Telegram refuses messages over 4096 characters. Alert texts easily run longer, so long replies are sent in parts.</summary>
public static class TelegramText
{
    /// <summary>A little under Telegram's limit, to stay clear of how it counts characters.</summary>
    public const int SafeLimit = 4000;

    /// <summary>
    /// Splits <paramref name="text"/> into parts of at most <paramref name="limit"/> characters, preferring to break between
    /// paragraphs, then between lines, then between words, and only then in the middle of a word. Nothing is lost except the
    /// whitespace at the breaks, and no part is empty.
    /// </summary>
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

            // A paragraph that is too long on its own: start it on a fresh part and cut it by lines.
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

    /// <summary>Cuts one very long line at the last space within the limit when there is one, else exactly at the limit.</summary>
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

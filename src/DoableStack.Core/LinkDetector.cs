using System.Text.RegularExpressions;

namespace DoableStack.Core;

/// <summary>
/// Finds links in free text. <b>Only https links are recognised</b> (decided 2026-12-16): an http:// link is treated as plain
/// text, is never stored as a task's link and is never opened. A link with embedded credentials
/// (<c>https://example.com@other.site</c>) is rejected too, because that form is a classic way to disguise the real host.
/// </summary>
public static partial class LinkDetector
{
    private const int MaxLength = 2048;

    // "https://" not glued to a preceding word character, then everything up to whitespace or a bracket-like delimiter.
    [GeneratedRegex(@"(?<![A-Za-z0-9+.\-])https://[^\s<>""'`\[\]{}|\\^]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Candidate();

    /// <summary>The first valid https link in <paramref name="text"/>, without trailing sentence punctuation; null if none.</summary>
    public static string? FindHttps(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (Match m in Candidate().Matches(text))
        {
            var url = TrimTrailing(m.Value);
            if (IsHttps(url)) return url;
        }
        return null;
    }

    /// <summary>True only for an absolute https URL with a host, no embedded credentials and a sane length.
    /// Everything that opens a link must check this first.</summary>
    public static bool IsHttps(string? url) =>
        !string.IsNullOrEmpty(url) && url.Length <= MaxLength &&
        !url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) && // Uri.TryCreate would silently trim these
        Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        u.Scheme == Uri.UriSchemeHttps && u.Host.Length > 0 && u.UserInfo.Length == 0;

    private static string TrimTrailing(string url)
    {
        while (url.Length > 0)
        {
            char last = url[^1];
            if (".,;:!?".Contains(last)) { url = url[..^1]; continue; }
            // A closing parenthesis belongs to the link only if the link opened one (Wikipedia-style addresses).
            if (last == ')' && url.Count(c => c == ')') > url.Count(c => c == '(')) { url = url[..^1]; continue; }
            break;
        }
        return url;
    }
}

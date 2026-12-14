using System.Text.RegularExpressions;

namespace AIQuotaMonitor.Activity;

/// <summary>Masks secrets before anything is stored, displayed or exposed over MCP.</summary>
public static class Redactor
{
    public const string Mask = "[masqué]";

    private static readonly Regex[] Patterns =
    {
        new(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(-----END [A-Z ]*PRIVATE KEY-----|$)", RegexOptions.Compiled),
        new(@"(?i)\b(Bearer|Basic)\s+[A-Za-z0-9._~+/=\-]{8,}", RegexOptions.Compiled),
        new(@"(?i)(authorization|x-api-key|api[-_ ]?key|apikey|access[-_ ]?token|refresh[-_ ]?token|id[-_ ]?token|client[-_ ]?secret|csrf[-_ ]?token|secret|token|passwd|password|pwd|mot de passe)([""']?\s*[:=]\s*[""']?)[^\s""',;&)}\]]{3,}", RegexOptions.Compiled),
        new(@"\beyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{4,}", RegexOptions.Compiled),
        new(@"\b(sk|rk|pk)-[A-Za-z0-9_\-]{16,}", RegexOptions.Compiled),
        new(@"\b(ghp|gho|ghu|ghs|ghr|github_pat)_[A-Za-z0-9_]{20,}", RegexOptions.Compiled),
        new(@"\bglpat-[A-Za-z0-9_\-]{16,}", RegexOptions.Compiled),
        new(@"\bxox[abprs]-[A-Za-z0-9\-]{10,}", RegexOptions.Compiled),
        new(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.Compiled),
        new(@"\bAIza[0-9A-Za-z_\-]{30,}", RegexOptions.Compiled),
        new(@"(?i)(://[^/\s:@]+:)[^@\s/]{3,}(@)", RegexOptions.Compiled),
        new(@"\b[A-Fa-f0-9]{40,}\b", RegexOptions.Compiled),
        new(@"\b[A-Za-z0-9+/_\-]{48,}={0,2}", RegexOptions.Compiled),
    };

    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var result = text;
        // Key/value patterns keep the key and the separator; the others are replaced whole.
        for (var i = 0; i < Patterns.Length; i++)
        {
            result = i switch
            {
                2 => Patterns[i].Replace(result, m => m.Groups[1].Value + m.Groups[2].Value + Mask),
                1 => Patterns[i].Replace(result, m => m.Groups[1].Value + " " + Mask),
                10 => Patterns[i].Replace(result, m => m.Groups[1].Value + Mask + m.Groups[2].Value),
                _ => Patterns[i].Replace(result, Mask),
            };
        }
        return result;
    }

    /// <summary>Single-line, redacted, shortened text for display.</summary>
    public static string Line(string? text, int max = 200)
    {
        var s = Regex.Replace(Clean(text), @"\s+", " ").Trim();
        return s.Length <= max ? s : s[..(max - 1)] + "…";
    }
}

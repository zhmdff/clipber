using Clipber.Models;
using System.Text.RegularExpressions;

namespace Clipber.Services;

/// <summary>Stateless utility that classifies a text string into a <see cref="ClipType"/>.</summary>
public static class TypeDetector
{
    private static readonly Regex UrlRegex = new(
        @"^(https?://|www\.)\S+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex EmailRegex = new(
        @"^[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}$",
        RegexOptions.Compiled);

    private static readonly Regex FilePathRegex = new(
        @"^([A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)",
        RegexOptions.Compiled);

    // Code heuristics: curly braces, semicolons, common keywords, indentation
    private static readonly string[] CodeKeywords =
        ["function", "class", "const ", "var ", "let ", "def ", "import ", "using ", "return ", "if (", "for (", "while (", "async ", "await ", "public ", "private ", "void "];

    public static ClipType Detect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ClipType.Unknown;

        var trimmed = text.Trim();

        if (UrlRegex.IsMatch(trimmed)) return ClipType.Url;
        if (EmailRegex.IsMatch(trimmed)) return ClipType.Email;
        if (FilePathRegex.IsMatch(trimmed)) return ClipType.FilePath;
        if (LooksLikeCode(text)) return ClipType.Code;

        return ClipType.Text;
    }

    private static bool LooksLikeCode(string text)
    {
        int score = 0;

        // Braces and semicolons are strong signals
        if (text.Contains('{') && text.Contains('}')) score += 2;
        if (text.Contains(';')) score += 1;

        // Indentation (tabs or 2+ spaces at line start)
        var lines = text.Split('\n');
        if (lines.Length > 2 && lines.Any(l => l.StartsWith("  ") || l.StartsWith("\t")))
            score += 1;

        // Keyword matching
        foreach (var kw in CodeKeywords)
            if (text.Contains(kw)) score += 1;

        return score >= 3;
    }
}

using System.Text.RegularExpressions;
using Clipber.Models;

namespace Clipber.Services;

public interface IClipSearchService
{
    Task<int> CountAsync(SearchQuery query);
    Task<List<ClipEntry>> SearchAsync(SearchQuery query);
    IReadOnlyList<TextMatchSpan> FindMatches(string? text, SearchQuery query);
    bool IsValidQuery(SearchQuery query, out string? error);
}

public readonly record struct TextMatchSpan(int Start, int Length);

public class ClipSearchService : IClipSearchService
{
    private readonly IStorageService _storage;

    public ClipSearchService(IStorageService storage)
    {
        _storage = storage;
    }

    public bool IsValidQuery(SearchQuery query, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(query.Text))
            return true;

        var mode = EffectiveMode(query);
        if (mode != SearchMode.Regex)
            return true;

        try
        {
            _ = new Regex(query.Text, RegexOptions.None, TimeSpan.FromSeconds(1));
            return true;
        }
        catch (ArgumentException ex)
        {
            error = $"Invalid regex: {ex.Message}";
            return false;
        }
    }

    public async Task<int> CountAsync(SearchQuery query)
    {
        if (!IsValidQuery(query, out _))
            return 0;

        var candidates = await _storage.QueryStructuralAsync(query);
        return candidates.Count(e => Matches(e, query));
    }

    public async Task<List<ClipEntry>> SearchAsync(SearchQuery query)
    {
        if (!IsValidQuery(query, out _))
            return new();

        var candidates = await _storage.QueryStructuralAsync(query);
        var matched = candidates.Where(e => Matches(e, query)).ToList();
        var skip = Math.Max(0, (query.Page - 1) * query.PageSize);
        return matched.Skip(skip).Take(query.PageSize).ToList();
    }

    public IReadOnlyList<TextMatchSpan> FindMatches(string? text, SearchQuery query)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(query.Text))
            return Array.Empty<TextMatchSpan>();

        if (!TryCreateMatcher(query, out var matcher) || matcher is null)
            return Array.Empty<TextMatchSpan>();

        return matcher.FindAll(text);
    }

    public bool Matches(ClipEntry entry, SearchQuery query)
    {
        if (string.IsNullOrWhiteSpace(query.Text))
            return true;

        if (!TryCreateMatcher(query, out var matcher) || matcher is null)
            return false;

        if (entry.TextContent is not null && matcher.IsMatch(entry.TextContent))
            return true;

        if (entry.SourceApp is not null && matcher.IsMatch(entry.SourceApp))
            return true;

        foreach (var tag in entry.Tags)
        {
            if (matcher.IsMatch(tag.Name))
                return true;
        }

        return false;
    }

    private static SearchMode EffectiveMode(SearchQuery query)
        => query.UseRegex ? SearchMode.Regex : query.Mode;

    private static bool TryCreateMatcher(SearchQuery query, out SearchMatcher? matcher)
    {
        matcher = null;
        if (string.IsNullOrWhiteSpace(query.Text))
            return false;

        try
        {
            matcher = SearchMatcher.Create(query.Text, EffectiveMode(query), query.CaseSensitive);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private sealed class SearchMatcher
    {
        private readonly Func<string, bool> _isMatch;
        private readonly Func<string, IReadOnlyList<TextMatchSpan>> _findAll;

        private SearchMatcher(Func<string, bool> isMatch, Func<string, IReadOnlyList<TextMatchSpan>> findAll)
        {
            _isMatch = isMatch;
            _findAll = findAll;
        }

        public bool IsMatch(string text) => _isMatch(text);
        public IReadOnlyList<TextMatchSpan> FindAll(string text) => _findAll(text);

        public static SearchMatcher Create(string pattern, SearchMode mode, bool caseSensitive)
        {
            var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var regexOptions = caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;
            var timeout = TimeSpan.FromSeconds(1);

            return mode switch
            {
                SearchMode.Regex => CreateRegex(pattern, regexOptions, timeout),
                SearchMode.WholeWord => CreateWholeWord(pattern, regexOptions, timeout),
                _ => CreateContains(pattern, comparison)
            };
        }

        private static SearchMatcher CreateContains(string pattern, StringComparison comparison)
        {
            return new SearchMatcher(
                text => text.Contains(pattern, comparison),
                text =>
                {
                    var spans = new List<TextMatchSpan>();
                    var start = 0;
                    while (start < text.Length)
                    {
                        var idx = text.IndexOf(pattern, start, comparison);
                        if (idx < 0) break;
                        spans.Add(new TextMatchSpan(idx, pattern.Length));
                        start = idx + Math.Max(1, pattern.Length);
                    }
                    return spans;
                });
        }

        private static SearchMatcher CreateWholeWord(string pattern, RegexOptions options, TimeSpan timeout)
        {
            var escaped = Regex.Escape(pattern);
            var rx = new Regex($@"\b{escaped}\b", options, timeout);
            return FromRegex(rx);
        }

        private static SearchMatcher CreateRegex(string pattern, RegexOptions options, TimeSpan timeout)
        {
            var rx = new Regex(pattern, options, timeout);
            return FromRegex(rx);
        }

        private static SearchMatcher FromRegex(Regex rx)
        {
            return new SearchMatcher(
                text => rx.IsMatch(text),
                text =>
                {
                    var spans = new List<TextMatchSpan>();
                    foreach (Match m in rx.Matches(text))
                    {
                        if (m.Length > 0)
                            spans.Add(new TextMatchSpan(m.Index, m.Length));
                    }
                    return spans;
                });
        }
    }
}

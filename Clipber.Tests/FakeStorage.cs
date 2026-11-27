using Clipber.Models;
using Clipber.Services;

namespace Clipber.Tests;

/// <summary>In-memory stand-in; only members that view models under test call are implemented.</summary>
internal sealed class FakeStorage : IStorageService
{
    public List<SearchQuery> Queries { get; } = new();
    public Func<SearchQuery, Task<List<ClipEntry>>> OnSearch { get; set; } =
        _ => Task.FromResult(new List<ClipEntry>());
    public Dictionary<string, string> Settings { get; } = new();

    public Task<List<ClipEntry>> SearchAsync(SearchQuery query)
    {
        Queries.Add(query);
        return OnSearch(query);
    }

    public Task PinAsync(int id, bool pinned) => Task.CompletedTask;
    public Task DeleteAsync(int id) => Task.CompletedTask;
    public Task<string?> GetSettingAsync(string key) => Task.FromResult(Settings.GetValueOrDefault(key));

    public Task SetSettingAsync(string key, string value)
    {
        Settings[key] = value;
        return Task.CompletedTask;
    }

    public Task SaveAsync(ClipEntry entry) => throw new NotSupportedException();
    public Task<int> CountAsync(SearchQuery query) => throw new NotSupportedException();
    public Task<List<ClipEntry>> QueryStructuralAsync(SearchQuery query) => throw new NotSupportedException();
    public Task<(List<ClipEntry> Items, int Total)> SearchPageSqlAsync(SearchQuery query, int skip, int take) => throw new NotSupportedException();
    public Task<byte[]?> GetImageDataAsync(int id) => throw new NotSupportedException();
    public Task<byte[]?> GetImageDataByHashAsync(string hash) => throw new NotSupportedException();
    public Task<HashSet<string>> GetAllReferencedImageHashesAsync() => throw new NotSupportedException();
    public Task<List<string>> GetDistinctSourceAppsAsync() => throw new NotSupportedException();
    public Task<ClipEntry?> GetByHashAsync(string hash) => throw new NotSupportedException();
    public Task PinManyAsync(IEnumerable<int> ids, bool pinned) => throw new NotSupportedException();
    public Task DeleteManyAsync(IEnumerable<int> ids) => throw new NotSupportedException();
    public Task ClearAllAsync() => throw new NotSupportedException();
    public Task AddTagAsync(int entryId, string tagName, string color = "#888888") => throw new NotSupportedException();
    public Task RemoveTagAsync(int entryId, int tagId) => throw new NotSupportedException();
    public Task<List<Tag>> GetAllTagsAsync() => throw new NotSupportedException();
    public Task<List<ClipEntry>> GetByIdsAsync(IEnumerable<int> ids) => throw new NotSupportedException();
    public Task ApplyRetentionPolicyAsync() => throw new NotSupportedException();
}

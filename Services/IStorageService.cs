using Clipber.Models;

namespace Clipber.Services;

public interface IStorageService
{
    Task SaveAsync(ClipEntry entry);
    Task<List<ClipEntry>> SearchAsync(SearchQuery query);
    Task<int> CountAsync(SearchQuery query);
    Task<List<ClipEntry>> QueryStructuralAsync(SearchQuery query);
    Task<(List<ClipEntry> Items, int Total)> SearchPageSqlAsync(SearchQuery query, int skip, int take);
    Task<byte[]?> GetImageDataAsync(int id);
    Task<byte[]?> GetImageDataByHashAsync(string hash);
    Task<HashSet<string>> GetAllReferencedImageHashesAsync();
    Task<List<string>> GetDistinctSourceAppsAsync();
    Task<ClipEntry?> GetByHashAsync(string hash);
    Task PinAsync(int id, bool pinned);
    Task PinManyAsync(IEnumerable<int> ids, bool pinned);
    Task DeleteAsync(int id);
    Task DeleteManyAsync(IEnumerable<int> ids);
    Task ClearAllAsync();
    Task AddTagAsync(int entryId, string tagName, string color = "#888888");
    Task RemoveTagAsync(int entryId, int tagId);
    Task<List<Tag>> GetAllTagsAsync();
    Task<List<ClipEntry>> GetByIdsAsync(IEnumerable<int> ids);
    Task ApplyRetentionPolicyAsync();
    Task<string?> GetSettingAsync(string key);
    Task SetSettingAsync(string key, string value);
}

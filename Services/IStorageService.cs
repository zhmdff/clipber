using Clipber.Models;

namespace Clipber.Services;

public interface IStorageService
{
    Task SaveAsync(ClipEntry entry);
    Task<List<ClipEntry>> SearchAsync(SearchQuery query);
    Task<int> CountAsync(SearchQuery query);
    Task<ClipEntry?> GetByHashAsync(string hash);
    Task PinAsync(int id, bool pinned);
    Task DeleteAsync(int id);
    Task ClearAllAsync();
    Task AddTagAsync(int entryId, string tagName, string color = "#888888");
    Task RemoveTagAsync(int entryId, int tagId);
    Task ApplyRetentionPolicyAsync();
    Task<string?> GetSettingAsync(string key);
    Task SetSettingAsync(string key, string value);
}

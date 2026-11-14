using System.Text.RegularExpressions;
using Clipber.Data;
using Clipber.Models;
using Microsoft.EntityFrameworkCore;

namespace Clipber.Services;

public class StorageService : IStorageService
{
    private readonly IDbContextFactory<AppDbContext>? _factory;
    private readonly AppDbContext? _fallbackDb;
    private readonly ImageStore? _imageStore;

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public StorageService(IDbContextFactory<AppDbContext> factory, ImageStore? imageStore = null)
    {
        _factory = factory;
        _imageStore = imageStore;
    }

    public StorageService(AppDbContext db, ImageStore? imageStore = null)
    {
        _fallbackDb = db;
        _imageStore = imageStore;
    }

    private readonly struct DbScope : IAsyncDisposable, IDisposable
    {
        private readonly AppDbContext _db;
        private readonly bool _dispose;

        public DbScope(AppDbContext db, bool dispose)
        {
            _db = db;
            _dispose = dispose;
        }

        public AppDbContext Db => _db;

        public void Dispose()
        {
            if (_dispose)
                _db.Dispose();
        }

        public ValueTask DisposeAsync()
        {
            if (_dispose)
                return _db.DisposeAsync();

            return ValueTask.CompletedTask;
        }
    }

    private async ValueTask<DbScope> GetDbContextAsync()
    {
        if (_factory != null)
        {
            var db = await _factory.CreateDbContextAsync();
            return new DbScope(db, true);
        }

        return new DbScope(_fallbackDb!, false);
    }

    public async Task SaveAsync(ClipEntry entry)
    {
        entry.CopiedAt = DateTime.UtcNow;

        if (entry.Type == ClipType.Image && entry.ImageData != null)
        {
            var (thumb, w, h, size) = ImageThumbnailHelper.ProcessImage(entry.ImageData);
            entry.Thumbnail = thumb;
            entry.ImageWidth = w;
            entry.ImageHeight = h;
            entry.ImageSizeBytes = size;

            if (_imageStore != null)
            {
                var hash = await _imageStore.SaveAsync(entry.ImageData);
                entry.ImageHash = hash;
            }
        }

        await using var scope = await GetDbContextAsync();
        scope.Db.ClipEntries.Add(entry);
        await scope.Db.SaveChangesAsync();
    }

    private static IQueryable<ClipEntry> BuildStructuralQuery(IQueryable<ClipEntry> baseQuery, SearchQuery q)
    {
        var query = baseQuery;

        if (q.FilterType.HasValue)
            query = query.Where(e => e.Type == q.FilterType.Value);

        if (q.PinnedOnly)
            query = query.Where(e => e.IsPinned);

        if (q.From.HasValue)
            query = query.Where(e => e.CopiedAt >= q.From.Value);

        if (q.To.HasValue)
            query = query.Where(e => e.CopiedAt <= q.To.Value);

        if (!string.IsNullOrEmpty(q.TagName))
            query = query.Where(e => e.ClipEntryTags.Any(ct => ct.Tag.Name == q.TagName));

        if (q.SourceApps is { Count: > 0 })
        {
            var apps = q.SourceApps.ToList();
            query = query.Where(e => e.SourceApp != null && apps.Contains(e.SourceApp));
        }

        if (!string.IsNullOrWhiteSpace(q.SourceText))
        {
            var sourcePattern = $"%{q.SourceText.Trim()}%";
            query = query.Where(e => e.SourceApp != null && EF.Functions.Like(e.SourceApp, sourcePattern));
        }

        return query;
    }

    private static IQueryable<ClipEntry> BuildFilteredQuery(IQueryable<ClipEntry> baseQuery, SearchQuery q)
    {
        var query = BuildStructuralQuery(baseQuery, q);

        if (!string.IsNullOrEmpty(q.Text) && !q.UseRegex)
        {
            var pattern = $"%{q.Text.Trim()}%";
            query = query.Where(e =>
                (e.TextContent != null && EF.Functions.Like(e.TextContent, pattern)) ||
                (e.SourceApp != null && EF.Functions.Like(e.SourceApp, pattern)) ||
                e.ClipEntryTags.Any(ct => EF.Functions.Like(ct.Tag.Name, pattern)));
        }

        return query;
    }

    public async Task<List<ClipEntry>> QueryStructuralAsync(SearchQuery q)
    {
        using (Perf.Measure("search.query"))
        {
            await using var scope = await GetDbContextAsync();
            return await BuildStructuralQuery(scope.Db.ClipEntries, q)
                .AsNoTracking()
                .Select(e => new ClipEntry
                {
                    Id = e.Id,
                    TextContent = e.TextContent,
                    FilePathsJson = e.FilePathsJson,
                    Type = e.Type,
                    CopiedAt = e.CopiedAt,
                    IsPinned = e.IsPinned,
                    SourceApp = e.SourceApp,
                    ContentHash = e.ContentHash,
                    ImageHash = e.ImageHash,
                    ImageWidth = e.ImageWidth,
                    ImageHeight = e.ImageHeight,
                    ImageSizeBytes = e.ImageSizeBytes,
                    Thumbnail = e.Thumbnail,
                    ClipEntryTags = e.ClipEntryTags.Select(ct => new ClipEntryTag
                    {
                        ClipEntryId = ct.ClipEntryId,
                        TagId = ct.TagId,
                        Tag = ct.Tag
                    }).ToList()
                })
                .OrderByDescending(e => e.IsPinned)
                .ThenByDescending(e => e.CopiedAt)
                .ToListAsync();
        }
    }

    public async Task<(List<ClipEntry> Items, int Total)> SearchPageSqlAsync(SearchQuery q, int skip, int take)
    {
        using (Perf.Measure("search.query"))
        {
            await using var scope = await GetDbContextAsync();
            var query = BuildFilteredQuery(scope.Db.ClipEntries, q);
            var total = await query.CountAsync();
            var items = await query
                .AsNoTracking()
                .OrderByDescending(e => e.IsPinned)
                .ThenByDescending(e => e.CopiedAt)
                .Select(e => new ClipEntry
                {
                    Id = e.Id,
                    TextContent = e.TextContent,
                    FilePathsJson = e.FilePathsJson,
                    Type = e.Type,
                    CopiedAt = e.CopiedAt,
                    IsPinned = e.IsPinned,
                    SourceApp = e.SourceApp,
                    ContentHash = e.ContentHash,
                    ImageHash = e.ImageHash,
                    ImageWidth = e.ImageWidth,
                    ImageHeight = e.ImageHeight,
                    ImageSizeBytes = e.ImageSizeBytes,
                    Thumbnail = e.Thumbnail,
                    ClipEntryTags = e.ClipEntryTags.Select(ct => new ClipEntryTag
                    {
                        ClipEntryId = ct.ClipEntryId,
                        TagId = ct.TagId,
                        Tag = ct.Tag
                    }).ToList()
                })
                .Skip(skip)
                .Take(take)
                .ToListAsync();

            return (items, total);
        }
    }

    public async Task<byte[]?> GetImageDataAsync(int id)
    {
        await using var scope = await GetDbContextAsync();
        var hash = await scope.Db.ClipEntries
            .Where(e => e.Id == id)
            .Select(e => e.ImageHash)
            .FirstOrDefaultAsync();

        if (string.IsNullOrWhiteSpace(hash) || _imageStore is null)
            return null;

        return await _imageStore.ReadAsync(hash);
    }

    public async Task<byte[]?> GetImageDataByHashAsync(string hash)
    {
        if (string.IsNullOrWhiteSpace(hash) || _imageStore is null)
            return null;

        return await _imageStore.ReadAsync(hash);
    }

    public async Task<HashSet<string>> GetAllReferencedImageHashesAsync()
    {
        await using var scope = await GetDbContextAsync();
        var hashes = await scope.Db.ClipEntries
            .Where(e => e.ImageHash != null && e.ImageHash != "")
            .Select(e => e.ImageHash!)
            .Distinct()
            .ToListAsync();

        return new HashSet<string>(hashes, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<List<string>> GetDistinctSourceAppsAsync()
    {
        await using var scope = await GetDbContextAsync();
        return await scope.Db.ClipEntries
            .Where(e => e.SourceApp != null && e.SourceApp != "")
            .Select(e => e.SourceApp!)
            .Distinct()
            .OrderBy(s => s)
            .ToListAsync();
    }

    public async Task<int> CountAsync(SearchQuery q)
    {
        await using var scope = await GetDbContextAsync();
        var query = BuildFilteredQuery(scope.Db.ClipEntries, q);

        if (!string.IsNullOrEmpty(q.Text) && q.UseRegex)
        {
            var results = await query.ToListAsync();
            try
            {
                var rx = new Regex(q.Text, RegexOptions.IgnoreCase);
                return results.Count(e => e.TextContent != null && rx.IsMatch(e.TextContent));
            }
            catch (RegexParseException)
            {
                return results.Count;
            }
        }

        return await query.CountAsync();
    }

    public async Task<List<ClipEntry>> SearchAsync(SearchQuery q)
    {
        using (Perf.Measure("search.query"))
        {
            await using var scope = await GetDbContextAsync();
            var pageSize = q.PageSize > 0 ? q.PageSize : 50;
            var query = BuildFilteredQuery(scope.Db.ClipEntries, q)
                .AsNoTracking()
                .Select(e => new ClipEntry
                {
                    Id = e.Id,
                    TextContent = e.TextContent,
                    FilePathsJson = e.FilePathsJson,
                    Type = e.Type,
                    CopiedAt = e.CopiedAt,
                    IsPinned = e.IsPinned,
                    SourceApp = e.SourceApp,
                    ContentHash = e.ContentHash,
                    ImageHash = e.ImageHash,
                    ImageWidth = e.ImageWidth,
                    ImageHeight = e.ImageHeight,
                    ImageSizeBytes = e.ImageSizeBytes,
                    Thumbnail = e.Thumbnail,
                    ClipEntryTags = e.ClipEntryTags.Select(ct => new ClipEntryTag
                    {
                        ClipEntryId = ct.ClipEntryId,
                        TagId = ct.TagId,
                        Tag = ct.Tag
                    }).ToList()
                })
                .OrderByDescending(e => e.IsPinned)
                .ThenByDescending(e => e.CopiedAt);

            if (!string.IsNullOrEmpty(q.Text) && q.UseRegex)
            {
                var results = await query.ToListAsync();
                try
                {
                    var rx = new Regex(q.Text, RegexOptions.IgnoreCase);
                    results = results.Where(e => e.TextContent != null && rx.IsMatch(e.TextContent)).ToList();
                }
                catch (RegexParseException)
                {
                }

                var skip = (q.Page - 1) * pageSize;
                return results.Skip(skip).Take(pageSize).ToList();
            }

            var skipPage = (q.Page - 1) * pageSize;
            return await query.Skip(skipPage).Take(pageSize).ToListAsync();
        }
    }

    public async Task<ClipEntry?> GetByHashAsync(string hash)
    {
        await using var scope = await GetDbContextAsync();
        return await scope.Db.ClipEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.ContentHash == hash);
    }

    public async Task PinAsync(int id, bool pinned)
    {
        await using var scope = await GetDbContextAsync();
        var entry = await scope.Db.ClipEntries.FindAsync(id);
        if (entry is null) return;
        entry.IsPinned = pinned;
        await scope.Db.SaveChangesAsync();
    }

    public async Task PinManyAsync(IEnumerable<int> ids, bool pinned)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return;
        await using var scope = await GetDbContextAsync();
        var entries = await scope.Db.ClipEntries.Where(e => idList.Contains(e.Id)).ToListAsync();
        foreach (var e in entries) e.IsPinned = pinned;
        await scope.Db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        await using var scope = await GetDbContextAsync();
        var entry = await scope.Db.ClipEntries.FindAsync(id);
        if (entry is null) return;
        var hash = entry.ImageHash;
        scope.Db.ClipEntries.Remove(entry);
        await scope.Db.SaveChangesAsync();

        if (!string.IsNullOrEmpty(hash) && _imageStore != null)
            await _imageStore.DeleteIfUnreferencedAsync(hash);
    }

    public async Task DeleteManyAsync(IEnumerable<int> ids)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return;
        await using var scope = await GetDbContextAsync();
        var entries = await scope.Db.ClipEntries.Where(e => idList.Contains(e.Id)).ToListAsync();
        var hashes = entries.Where(e => !string.IsNullOrEmpty(e.ImageHash)).Select(e => e.ImageHash!).Distinct().ToList();
        scope.Db.ClipEntries.RemoveRange(entries);
        await scope.Db.SaveChangesAsync();

        if (_imageStore != null)
        {
            foreach (var hash in hashes)
                await _imageStore.DeleteIfUnreferencedAsync(hash);
        }
    }

    public async Task ClearAllAsync()
    {
        await using var scope = await GetDbContextAsync();
        var entries = await scope.Db.ClipEntries.Where(e => !e.IsPinned).ToListAsync();
        var hashes = entries.Where(e => !string.IsNullOrEmpty(e.ImageHash)).Select(e => e.ImageHash!).Distinct().ToList();
        scope.Db.ClipEntries.RemoveRange(entries);
        await scope.Db.SaveChangesAsync();

        if (_imageStore != null)
        {
            foreach (var hash in hashes)
                await _imageStore.DeleteIfUnreferencedAsync(hash);
        }
    }

    public async Task AddTagAsync(int entryId, string tagName, string color = "#888888")
    {
        await using var scope = await GetDbContextAsync();
        var entry = await scope.Db.ClipEntries.FindAsync(entryId);
        if (entry is null) return;

        var tag = await scope.Db.Tags.FirstOrDefaultAsync(t => t.Name == tagName);
        if (tag is null)
        {
            tag = new Tag { Name = tagName, Color = color };
            scope.Db.Tags.Add(tag);
            await scope.Db.SaveChangesAsync();
        }

        var exists = await scope.Db.ClipEntryTags.AnyAsync(ct => ct.ClipEntryId == entryId && ct.TagId == tag.Id);
        if (!exists)
        {
            scope.Db.ClipEntryTags.Add(new ClipEntryTag { ClipEntryId = entryId, TagId = tag.Id });
            await scope.Db.SaveChangesAsync();
        }
    }

    public async Task RemoveTagAsync(int entryId, int tagId)
    {
        await using var scope = await GetDbContextAsync();
        var ct = await scope.Db.ClipEntryTags.FindAsync(entryId, tagId);
        if (ct is null) return;
        scope.Db.ClipEntryTags.Remove(ct);
        await scope.Db.SaveChangesAsync();
    }

    public async Task<List<Tag>> GetAllTagsAsync()
    {
        await using var scope = await GetDbContextAsync();
        return await scope.Db.Tags.OrderBy(t => t.Name).ToListAsync();
    }

    public async Task<List<ClipEntry>> GetByIdsAsync(IEnumerable<int> ids)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return new();
        await using var scope = await GetDbContextAsync();
        return await scope.Db.ClipEntries
            .Include(e => e.ClipEntryTags).ThenInclude(ct => ct.Tag)
            .Where(e => idList.Contains(e.Id))
            .ToListAsync();
    }

    public async Task ApplyRetentionPolicyAsync()
    {
        var mode = await GetSettingAsync("RetentionMode") ?? "Forever";
        await using var scope = await GetDbContextAsync();

        if (mode == "Days")
        {
            var days = int.Parse(await GetSettingAsync("RetentionDays") ?? "30");
            var cutoff = DateTime.UtcNow.AddDays(-days);
            var toDelete = await scope.Db.ClipEntries
                .Where(e => !e.IsPinned && e.CopiedAt < cutoff)
                .ToListAsync();

            var hashes = toDelete.Where(e => !string.IsNullOrEmpty(e.ImageHash)).Select(e => e.ImageHash!).Distinct().ToList();
            scope.Db.ClipEntries.RemoveRange(toDelete);
            await scope.Db.SaveChangesAsync();

            if (_imageStore != null)
            {
                foreach (var hash in hashes)
                    await _imageStore.DeleteIfUnreferencedAsync(hash);
            }
        }
        else if (mode == "Count")
        {
            var maxCount = int.Parse(await GetSettingAsync("RetentionCount") ?? "500");
            var totalUnpinned = await scope.Db.ClipEntries.CountAsync(e => !e.IsPinned);
            if (totalUnpinned > maxCount)
            {
                var toDelete = await scope.Db.ClipEntries
                    .Where(e => !e.IsPinned)
                    .OrderBy(e => e.CopiedAt)
                    .Take(totalUnpinned - maxCount)
                    .ToListAsync();

                var hashes = toDelete.Where(e => !string.IsNullOrEmpty(e.ImageHash)).Select(e => e.ImageHash!).Distinct().ToList();
                scope.Db.ClipEntries.RemoveRange(toDelete);
                await scope.Db.SaveChangesAsync();

                if (_imageStore != null)
                {
                    foreach (var hash in hashes)
                        await _imageStore.DeleteIfUnreferencedAsync(hash);
                }
            }
        }
    }

    public async Task<string?> GetSettingAsync(string key)
    {
        await using var scope = await GetDbContextAsync();
        return (await scope.Db.AppSettings.FirstOrDefaultAsync(s => s.Key == key))?.Value;
    }

    public async Task SetSettingAsync(string key, string value)
    {
        await using var scope = await GetDbContextAsync();
        var setting = await scope.Db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (setting is null)
        {
            scope.Db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        }
        else
        {
            setting.Value = value;
        }
        await scope.Db.SaveChangesAsync();
    }
}

using Clipber.Data;
using Clipber.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace Clipber.Services;

public class StorageService : IStorageService
{
    private readonly AppDbContext _db;

    public StorageService(AppDbContext db)
    {
        _db = db;
        _db.Database.EnsureCreated();
    }

    // ── Save ────────────────────────────────────────────────────────────────

    public async Task SaveAsync(ClipEntry entry)
    {
        entry.CopiedAt = DateTime.UtcNow;
        _db.ClipEntries.Add(entry);
        await _db.SaveChangesAsync();
    }

    // ── Search ──────────────────────────────────────────────────────────────

    private IQueryable<ClipEntry> BuildStructuralQuery(SearchQuery q)
    {
        IQueryable<ClipEntry> query = _db.ClipEntries;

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

    private IQueryable<ClipEntry> BuildFilteredQuery(SearchQuery q)
    {
        var query = BuildStructuralQuery(q);

        // Popup / legacy path: plain contains on text content only
        if (!string.IsNullOrEmpty(q.Text) && !q.UseRegex)
            query = query.Where(e => e.TextContent != null && EF.Functions.Like(e.TextContent, $"%{q.Text}%"));

        return query;
    }

    public async Task<List<ClipEntry>> QueryStructuralAsync(SearchQuery q)
    {
        return await BuildStructuralQuery(q)
            .Include(e => e.ClipEntryTags)
                .ThenInclude(ct => ct.Tag)
            .OrderByDescending(e => e.IsPinned)
            .ThenByDescending(e => e.CopiedAt)
            .ToListAsync();
    }

    public async Task<List<string>> GetDistinctSourceAppsAsync()
    {
        return await _db.ClipEntries
            .Where(e => e.SourceApp != null && e.SourceApp != "")
            .Select(e => e.SourceApp!)
            .Distinct()
            .OrderBy(s => s)
            .ToListAsync();
    }

    public async Task<int> CountAsync(SearchQuery q)
    {
        var query = BuildFilteredQuery(q);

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
        var query = BuildFilteredQuery(q)
            .Include(e => e.ClipEntryTags)
                .ThenInclude(ct => ct.Tag)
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
                // Invalid regex — return unfiltered
            }

            var skip = (q.Page - 1) * q.PageSize;
            return results.Skip(skip).Take(q.PageSize).ToList();
        }

        var skipPage = (q.Page - 1) * q.PageSize;
        return await query.Skip(skipPage).Take(q.PageSize).ToListAsync();
    }

    // ── Lookup by hash ──────────────────────────────────────────────────────

    public async Task<ClipEntry?> GetByHashAsync(string hash)
        => await _db.ClipEntries.FirstOrDefaultAsync(e => e.ContentHash == hash);

    // ── Pin ─────────────────────────────────────────────────────────────────

    public async Task PinAsync(int id, bool pinned)
    {
        var entry = await _db.ClipEntries.FindAsync(id);
        if (entry is null) return;
        entry.IsPinned = pinned;
        await _db.SaveChangesAsync();
    }

    public async Task PinManyAsync(IEnumerable<int> ids, bool pinned)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return;
        var entries = await _db.ClipEntries.Where(e => idList.Contains(e.Id)).ToListAsync();
        foreach (var e in entries) e.IsPinned = pinned;
        await _db.SaveChangesAsync();
    }

    // ── Delete ──────────────────────────────────────────────────────────────

    public async Task DeleteAsync(int id)
    {
        var entry = await _db.ClipEntries.FindAsync(id);
        if (entry is null) return;
        _db.ClipEntries.Remove(entry);
        await _db.SaveChangesAsync();
    }

    public async Task DeleteManyAsync(IEnumerable<int> ids)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return;
        var entries = await _db.ClipEntries.Where(e => idList.Contains(e.Id)).ToListAsync();
        _db.ClipEntries.RemoveRange(entries);
        await _db.SaveChangesAsync();
    }

    public async Task ClearAllAsync()
    {
        _db.ClipEntries.RemoveRange(_db.ClipEntries.Where(e => !e.IsPinned));
        await _db.SaveChangesAsync();
    }

    // ── Tags ─────────────────────────────────────────────────────────────────

    public async Task AddTagAsync(int entryId, string tagName, string color = "#888888")
    {
        var entry = await _db.ClipEntries.FindAsync(entryId);
        if (entry is null) return;

        var tag = await _db.Tags.FirstOrDefaultAsync(t => t.Name == tagName);
        if (tag is null)
        {
            tag = new Tag { Name = tagName, Color = color };
            _db.Tags.Add(tag);
            await _db.SaveChangesAsync();
        }

        var exists = await _db.ClipEntryTags.AnyAsync(ct => ct.ClipEntryId == entryId && ct.TagId == tag.Id);
        if (!exists)
        {
            _db.ClipEntryTags.Add(new ClipEntryTag { ClipEntryId = entryId, TagId = tag.Id });
            await _db.SaveChangesAsync();
        }
    }

    public async Task RemoveTagAsync(int entryId, int tagId)
    {
        var ct = await _db.ClipEntryTags.FindAsync(entryId, tagId);
        if (ct is null) return;
        _db.ClipEntryTags.Remove(ct);
        await _db.SaveChangesAsync();
    }

    public async Task<List<Tag>> GetAllTagsAsync()
        => await _db.Tags.OrderBy(t => t.Name).ToListAsync();

    public async Task<List<ClipEntry>> GetByIdsAsync(IEnumerable<int> ids)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return new();
        return await _db.ClipEntries
            .Include(e => e.ClipEntryTags).ThenInclude(ct => ct.Tag)
            .Where(e => idList.Contains(e.Id))
            .ToListAsync();
    }

    // ── Retention ───────────────────────────────────────────────────────────

    public async Task ApplyRetentionPolicyAsync()
    {
        var mode = await GetSettingAsync("RetentionMode") ?? "Forever";

        if (mode == "Days")
        {
            var days = int.Parse(await GetSettingAsync("RetentionDays") ?? "30");
            var cutoff = DateTime.UtcNow.AddDays(-days);
            _db.ClipEntries.RemoveRange(
                _db.ClipEntries.Where(e => !e.IsPinned && e.CopiedAt < cutoff));
            await _db.SaveChangesAsync();
        }
        else if (mode == "Count")
        {
            var maxCount = int.Parse(await GetSettingAsync("RetentionCount") ?? "500");
            var totalUnpinned = await _db.ClipEntries.CountAsync(e => !e.IsPinned);
            if (totalUnpinned > maxCount)
            {
                var toDelete = _db.ClipEntries
                    .Where(e => !e.IsPinned)
                    .OrderBy(e => e.CopiedAt)
                    .Take(totalUnpinned - maxCount);
                _db.ClipEntries.RemoveRange(toDelete);
                await _db.SaveChangesAsync();
            }
        }
        // Forever: no action
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    public async Task<string?> GetSettingAsync(string key)
        => (await _db.AppSettings.FirstOrDefaultAsync(s => s.Key == key))?.Value;

    public async Task SetSettingAsync(string key, string value)
    {
        var setting = await _db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (setting is null)
        {
            _db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        }
        else
        {
            setting.Value = value;
        }
        await _db.SaveChangesAsync();
    }
}

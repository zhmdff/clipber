using Clipber.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Clipber.Data;

public class AppDbContext : DbContext
{
    public AppDbContext() { }

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<ClipEntry> ClipEntries => Set<ClipEntry>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<ClipEntryTag> ClipEntryTags => Set<ClipEntryTag>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (!options.IsConfigured)
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "ClipboardVault");
            Directory.CreateDirectory(dir);
            var dbPath = Path.Combine(dir, "vault.db");
            options.UseSqlite($"Data Source={dbPath}");
            options.LogTo(
                message => Log.Debug("{EfCommand}", message),
                new[] { RelationalEventId.CommandExecuted },
                LogLevel.Debug);
        }
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<ClipEntryTag>()
            .HasKey(ct => new { ct.ClipEntryId, ct.TagId });

        model.Entity<ClipEntryTag>()
            .HasOne(ct => ct.ClipEntry)
            .WithMany(e => e.ClipEntryTags)
            .HasForeignKey(ct => ct.ClipEntryId);

        model.Entity<ClipEntryTag>()
            .HasOne(ct => ct.Tag)
            .WithMany(t => t.ClipEntryTagsNav)
            .HasForeignKey(ct => ct.TagId);

        model.Entity<ClipEntry>()
            .HasIndex(e => e.CopiedAt);

        model.Entity<ClipEntry>()
            .HasIndex(e => e.Type);

        model.Entity<ClipEntry>()
            .HasIndex(e => e.IsPinned);

        model.Entity<ClipEntry>()
            .HasIndex(e => e.ContentHash);

        model.Entity<ClipEntry>()
            .HasIndex(e => e.ImageHash);

        model.Entity<AppSetting>()
            .HasIndex(s => s.Key)
            .IsUnique();

        model.Entity<AppSetting>().HasData(
            new AppSetting { Id = 1, Key = "RetentionMode", Value = "Forever" },
            new AppSetting { Id = 2, Key = "RetentionDays", Value = "30" },
            new AppSetting { Id = 3, Key = "RetentionCount", Value = "500" },
            new AppSetting { Id = 4, Key = "HotkeyModifiers", Value = "WinShift" },
            new AppSetting { Id = 5, Key = "HotkeyKey", Value = "V" },
            new AppSetting { Id = 6, Key = "ExcludedApps", Value = "[]" }
        );
    }
}

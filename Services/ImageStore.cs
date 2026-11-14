using System.IO;
using System.Security.Cryptography;
using Clipber.Data;
using Microsoft.EntityFrameworkCore;

namespace Clipber.Services;

public class ImageStore
{
    private readonly string _rootDir;
    private readonly Func<string, Task<bool>>? _referenceChecker;

    public ImageStore(string rootDir, Func<string, Task<bool>>? referenceChecker = null)
    {
        _rootDir = rootDir;
        _referenceChecker = referenceChecker;
        Directory.CreateDirectory(_rootDir);
    }

    public ImageStore(IDbContextFactory<AppDbContext> dbFactory)
        : this(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipboardVault", "images"),
            async hash =>
            {
                await using var db = await dbFactory.CreateDbContextAsync();
                return await db.ClipEntries.AnyAsync(e => e.ImageHash == hash);
            })
    {
    }

    public string GetPath(string hash)
    {
        if (string.IsNullOrWhiteSpace(hash) || hash.Length < 2)
            throw new ArgumentException("Invalid image hash", nameof(hash));

        var prefix = hash[..2];
        return Path.Combine(_rootDir, prefix, $"{hash}.png");
    }

    public async Task<string> SaveAsync(byte[] imageBytes)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);

        var hashBytes = SHA256.HashData(imageBytes);
        var hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        var targetPath = GetPath(hash);

        if (File.Exists(targetPath))
            return hash;

        var targetDir = Path.GetDirectoryName(targetPath)!;
        Directory.CreateDirectory(targetDir);

        var tempPath = Path.Combine(targetDir, $"{hash}.tmp.{Guid.NewGuid():N}");
        await File.WriteAllBytesAsync(tempPath, imageBytes);

        try
        {
            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch (IOException)
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);

            if (!File.Exists(targetPath))
                throw;
        }

        return hash;
    }

    public async Task<byte[]?> ReadAsync(string hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
            return null;

        var path = GetPath(hash);
        if (!File.Exists(path))
            return null;

        return await File.ReadAllBytesAsync(path);
    }

    public async Task<bool> DeleteIfUnreferencedAsync(string hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
            return false;

        if (_referenceChecker != null)
        {
            var isReferenced = await _referenceChecker(hash);
            if (isReferenced)
                return false;
        }

        return DeleteFileIfExists(hash);
    }

    public async Task<bool> DeleteIfUnreferencedAsync(string hash, Func<string, Task<bool>> isReferenced)
    {
        if (string.IsNullOrWhiteSpace(hash))
            return false;

        var referenced = await isReferenced(hash);
        if (referenced)
            return false;

        return DeleteFileIfExists(hash);
    }

    private bool DeleteFileIfExists(string hash)
    {
        var path = GetPath(hash);
        if (!File.Exists(path))
            return false;

        File.Delete(path);

        var dir = Path.GetDirectoryName(path);
        if (dir != null && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
        {
            try
            {
                Directory.Delete(dir);
            }
            catch (IOException)
            {
            }
        }

        return true;
    }

    public async Task<int> CleanupOrphansAsync(Func<Task<HashSet<string>>> getAllReferencedHashes)
    {
        if (!Directory.Exists(_rootDir))
            return 0;

        var referenced = await getAllReferencedHashes();
        var deleted = 0;

        foreach (var file in Directory.EnumerateFiles(_rootDir, "*.png", SearchOption.AllDirectories))
        {
            var fileName = Path.GetFileNameWithoutExtension(file);
            if (!referenced.Contains(fileName))
            {
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch (IOException)
                {
                }
            }
        }

        return deleted;
    }
}

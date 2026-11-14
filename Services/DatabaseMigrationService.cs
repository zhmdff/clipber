using System.Data;
using System.Diagnostics;
using System.IO;
using Microsoft.Data.Sqlite;
using Serilog;

namespace Clipber.Services;

public class DatabaseMigrationService
{
    private readonly string _dbPath;
    private readonly ImageStore _imageStore;

    public DatabaseMigrationService(string dbPath, ImageStore imageStore)
    {
        _dbPath = dbPath;
        _imageStore = imageStore;
    }

    public async Task MigrateAsync()
    {
        using (Perf.Measure("db.migration"))
        {
            if (!File.Exists(_dbPath))
                return;

            var bakPath = _dbPath + ".bak";
            if (!File.Exists(bakPath))
            {
                File.Copy(_dbPath, bakPath, overwrite: false);
            }

            var connectionString = $"Data Source={_dbPath}";
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync();

            var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var pragmaCmd = connection.CreateCommand())
            {
                pragmaCmd.CommandText = "PRAGMA table_info(ClipEntries);";
                await using var reader = await pragmaCmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    existingColumns.Add(reader.GetString(1));
                }
            }

            if (!existingColumns.Contains("ImageHash"))
            {
                await ExecuteNonQueryAsync(connection, "ALTER TABLE ClipEntries ADD COLUMN ImageHash TEXT;");
                await ExecuteNonQueryAsync(connection, "ALTER TABLE ClipEntries ADD COLUMN ImageWidth INTEGER;");
                await ExecuteNonQueryAsync(connection, "ALTER TABLE ClipEntries ADD COLUMN ImageHeight INTEGER;");
                await ExecuteNonQueryAsync(connection, "ALTER TABLE ClipEntries ADD COLUMN ImageSizeBytes INTEGER;");
                await ExecuteNonQueryAsync(connection, "ALTER TABLE ClipEntries ADD COLUMN Thumbnail BLOB;");
                await ExecuteNonQueryAsync(connection, "CREATE INDEX IF NOT EXISTS IX_ClipEntries_ImageHash ON ClipEntries(ImageHash);");
            }

            if (!existingColumns.Contains("ImageData"))
                return;

            var sw = Stopwatch.StartNew();
            var totalProcessed = 0;
            var filesWritten = 0;
            var duplicatesSkipped = 0;

            while (true)
            {
                var batch = new List<(int Id, byte[] Bytes)>();
                await using (var selectCmd = connection.CreateCommand())
                {
                    selectCmd.CommandText = "SELECT Id, ImageData FROM ClipEntries WHERE ImageData IS NOT NULL LIMIT 50;";
                    await using var reader = await selectCmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        var id = reader.GetInt32(0);
                        var len = reader.GetBytes(1, 0, null, 0, 0);
                        var buffer = new byte[len];
                        reader.GetBytes(1, 0, buffer, 0, (int)len);
                        batch.Add((id, buffer));
                    }
                }

                if (batch.Count == 0)
                    break;

                await using var transaction = await connection.BeginTransactionAsync();
                await using var updateCmd = connection.CreateCommand();
                updateCmd.Transaction = (SqliteTransaction)transaction;
                updateCmd.CommandText = @"
                    UPDATE ClipEntries
                    SET ImageHash = @h,
                        ImageWidth = @w,
                        ImageHeight = @hgt,
                        ImageSizeBytes = @s,
                        Thumbnail = @t,
                        ImageData = NULL
                    WHERE Id = @id;";

                var pId = updateCmd.Parameters.Add("@id", SqliteType.Integer);
                var pHash = updateCmd.Parameters.Add("@h", SqliteType.Text);
                var pW = updateCmd.Parameters.Add("@w", SqliteType.Integer);
                var pHgt = updateCmd.Parameters.Add("@hgt", SqliteType.Integer);
                var pS = updateCmd.Parameters.Add("@s", SqliteType.Integer);
                var pT = updateCmd.Parameters.Add("@t", SqliteType.Blob);

                foreach (var item in batch)
                {
                    var (thumb, w, h, size) = ImageThumbnailHelper.ProcessImage(item.Bytes);
                    var filePathBefore = _imageStore.GetPath(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(item.Bytes)).ToLowerInvariant());
                    var alreadyExists = File.Exists(filePathBefore);

                    var hash = await _imageStore.SaveAsync(item.Bytes);
                    if (alreadyExists)
                        duplicatesSkipped++;
                    else
                        filesWritten++;

                    pId.Value = item.Id;
                    pHash.Value = hash;
                    pW.Value = (object?)w ?? DBNull.Value;
                    pHgt.Value = (object?)h ?? DBNull.Value;
                    pS.Value = size;
                    pT.Value = (object?)thumb ?? DBNull.Value;

                    await updateCmd.ExecuteNonQueryAsync();
                    totalProcessed++;
                }

                await transaction.CommitAsync();
            }

            try
            {
                await ExecuteNonQueryAsync(connection, "ALTER TABLE ClipEntries DROP COLUMN ImageData;");
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to drop ImageData column");
            }

            try
            {
                await ExecuteNonQueryAsync(connection, "VACUUM;");
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to run VACUUM");
            }

            sw.Stop();
            Log.Information(
                "Database migration completed: {RowCount} rows migrated, {FilesWritten} files written, {DuplicatesSkipped} duplicates skipped in {ElapsedMs}ms",
                totalProcessed,
                filesWritten,
                duplicatesSkipped,
                sw.ElapsedMilliseconds);
        }
    }

    private static async Task ExecuteNonQueryAsync(SqliteConnection connection, string sql)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}

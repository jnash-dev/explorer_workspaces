using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ExplorerWorkspaces.Models;

namespace ExplorerWorkspaces.Services;

public static class WorkspaceStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExplorerWorkspaces");

    public static string DataFile => Path.Combine(DataDir, "workspaces.json");
    public static string BackupFile => DataFile + ".bak";

    public static WorkspaceStore Load()
    {
        if (!File.Exists(DataFile))
        {
            // If main file is missing but a backup exists, recover instead of silently starting fresh.
            if (File.Exists(BackupFile))
            {
                var recovered = TryLoadFromPath(BackupFile);
                if (recovered != null)
                {
                    Normalize(recovered);
                    try { Save(recovered); } catch { /* best-effort restore */ }
                    return recovered;
                }
            }

            // Check for timestamped corrupt backups as a last resort.
            var latestCorrupt = GetLatestBackup("*.corrupt-*");
            if (latestCorrupt != null)
            {
                var recovered = TryLoadFromPath(latestCorrupt);
                if (recovered != null)
                {
                    Normalize(recovered);
                    try { Save(recovered); } catch { /* best-effort restore */ }
                    return recovered;
                }
            }

            return CreateDefaultStore();
        }

        try
        {
            var json = ReadAllTextShared(DataFile);
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("Workspace file is empty.");

            var store = JsonSerializer.Deserialize<WorkspaceStore>(json, JsonOptions);
            if (store == null)
                throw new InvalidDataException("Workspace file could not be parsed.");

            Normalize(store);
            return store;
        }
        catch (Exception ex)
        {
            // Do NOT silently reset user data. Back up the unreadable file and try rolling backup.
            try
            {
                if (File.Exists(DataFile))
                {
                    var backup = DataFile + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Copy(DataFile, backup, overwrite: false);
                }
            }
            catch { /* ignore */ }

            // Try auto-recovery from rolling backup before failing.
            if (File.Exists(BackupFile))
            {
                var recovered = TryLoadFromPath(BackupFile);
                if (recovered != null)
                {
                    Normalize(recovered);
                    try { Save(recovered); } catch { /* best-effort */ }
                    return recovered;
                }
            }

            throw new InvalidOperationException(
                $"Failed to load workspace data from '{DataFile}'. A backup was attempted (.corrupt-*). " +
                "Close other ExplorerWorkspaces instances and check the JSON/backup files before restarting.",
                ex);
        }
    }

    private static WorkspaceStore? TryLoadFromPath(string path)
    {
        try
        {
            var json = ReadAllTextShared(path);
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize<WorkspaceStore>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static string? GetLatestBackup(string pattern)
    {
        try
        {
            var dir = Path.GetDirectoryName(DataFile);
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, Path.GetFileName(DataFile) + pattern)
                .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    private static string ReadAllTextShared(string path)
    {
        // Allow reads even if another process is writing/holding the file.
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        return sr.ReadToEnd();
    }

    public static void Save(WorkspaceStore store)
    {
        Directory.CreateDirectory(DataDir);
        var json = JsonSerializer.Serialize(store, JsonOptions);
        var tmp = DataFile + ".tmp." + Guid.NewGuid().ToString("N");

        // Write temp file first.
        File.WriteAllText(tmp, json);

        // Keep rolling backup of last known-good file before replacing it.
        if (File.Exists(DataFile))
        {
            try { File.Copy(DataFile, BackupFile, overwrite: true); }
            catch { /* backup is best-effort; do not block save */ }
        }

        File.Move(tmp, DataFile, overwrite: true);
    }

    private static void Normalize(WorkspaceStore store)
    {
        store.Groups ??= new System.Collections.ObjectModel.ObservableCollection<WorkspaceGroup>();
        foreach (var g in store.Groups)
        {
            g.Items ??= new System.Collections.ObjectModel.ObservableCollection<WorkspaceItem>();
            if (string.IsNullOrWhiteSpace(g.Color)) g.Color = "#4F8EF7";
            foreach (var i in g.Items)
            {
                if (string.IsNullOrWhiteSpace(i.Kind)) i.Kind = "folder";
                if (i.Id == null) i.Id = Guid.NewGuid().ToString("N");
            }
            if (string.IsNullOrWhiteSpace(g.Id)) g.Id = Guid.NewGuid().ToString("N");
        }
    }

    public static WorkspaceStore CreateDefaultStore()
    {
        var store = new WorkspaceStore();
        store.Groups.Add(new WorkspaceGroup
        {
            Name = "Battlefield 1943 Mod",
            Color = "#E07A2F",
            Description = "Example workspace - add your BF1943 folders here",
            Items =
            {
                new WorkspaceItem { Name = "Mods Folder", Path = @"C:\Games\Battlefield 1943\Mods" },
                new WorkspaceItem { Name = "Tools", Path = @"C:\Games\Battlefield 1943\Tools" }
            }
        });
        store.Groups.Add(new WorkspaceGroup
        {
            Name = "General",
            Color = "#4F8EF7",
            Description = "Miscellaneous folders",
            IsExpanded = false
        });
        return store;
    }
}


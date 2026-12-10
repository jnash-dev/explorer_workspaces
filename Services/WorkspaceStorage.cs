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

    public static WorkspaceStore Load()
    {
        if (!File.Exists(DataFile))
            return CreateDefaultStore();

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
            // Do NOT silently reset user data. Back up the unreadable file and surface the error.
            try
            {
                if (File.Exists(DataFile))
                {
                    var backup = DataFile + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Copy(DataFile, backup, overwrite: false);
                }
            }
            catch { /* ignore */ }

            throw new InvalidOperationException(
                $"Failed to load workspace data from '{DataFile}'. A backup was attempted (.corrupt-*). " +
                "Close other ExplorerWorkspaces instances and check the JSON file before restarting.",
                ex);
        }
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
        var tmp = DataFile + ".tmp";
        File.WriteAllText(tmp, json);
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


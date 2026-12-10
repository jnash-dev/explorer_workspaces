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
        try
        {
            if (!File.Exists(DataFile))
                return CreateDefaultStore();

            var json = File.ReadAllText(DataFile);
            var store = JsonSerializer.Deserialize<WorkspaceStore>(json, JsonOptions);
            if (store == null) return CreateDefaultStore();
            Normalize(store);
            return store;
        }
        catch
        {
            // If file is corrupted, keep a backup and start fresh.
            try
            {
                if (File.Exists(DataFile))
                {
                    var backup = DataFile + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Copy(DataFile, backup, overwrite: false);
                }
            }
            catch { /* ignore */ }

            return CreateDefaultStore();
        }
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


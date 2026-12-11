using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace ExplorerWorkspaces.Models;

public class WorkspaceItem : INotifyPropertyChanged
{
    private string _name = "";
    private string _path = "";
    private string _kind = "folder"; // folder | file | command | url
    private string _tags = "";
    private string _command = "";
    private string _arguments = "";
    private string _color = "#DCB67A";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get => _name; set { _name = value; OnPropertyChanged(); } }
    public string Path { get => _path; set { _path = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayPath)); OnPropertyChanged(nameof(ExistsOnDisk)); OnPropertyChanged(nameof(StatusText)); } }
    public string Kind { get => _kind; set { _kind = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); } }
    public string Tags { get => _tags; set { _tags = value; OnPropertyChanged(); } }
    public string Command { get => _command; set { _command = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayPath)); } }
    public string Arguments { get => _arguments; set { _arguments = value; OnPropertyChanged(); } }
    public string Color { get => _color; set { _color = value; OnPropertyChanged(); } }
    public DateTime AddedAt { get; set; } = DateTime.Now;

    public string DisplayPath
    {
        get
        {
            if (string.Equals(Kind, "command", StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrWhiteSpace(Arguments) ? Command : $"{Command} {Arguments}";
            return string.IsNullOrWhiteSpace(Path) ? "" : Path;
        }
    }

    public bool ExistsOnDisk
    {
        get
        {
            if (string.Equals(Kind, "command", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(Kind, "terminal-tab", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(Kind, "url", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.IsNullOrWhiteSpace(Path)) return false;
            return Directory.Exists(Path) || File.Exists(Path);
        }
    }

    public string StatusText
    {
        get
        {
            if (string.Equals(Kind, "url", StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrWhiteSpace(Path) ? "URL (empty)" : "URL";

            if (string.Equals(Kind, "terminal-cmd", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(Path)) return "Terminal preset";
                if (Directory.Exists(Path)) return "Terminal preset";
                return "Terminal preset (missing dir)";
            }

            if (string.Equals(Kind, "terminal-tab", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(Command)) return "Terminal tab (no executable)";
                if (!string.IsNullOrWhiteSpace(Path) && !Directory.Exists(Path) && !File.Exists(Path))
                    return "Terminal tab (missing dir)";
                return "Terminal tab";
            }

            if (string.Equals(Kind, "command", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(Command)) return "Command (empty)";
                if (!string.IsNullOrWhiteSpace(Path) && !Directory.Exists(Path) && !File.Exists(Path))
                    return "Command (missing workdir)";
                return "Command";
            }

            if (string.IsNullOrWhiteSpace(Path)) return "No path";
            if (Directory.Exists(Path)) return "Folder";
            if (File.Exists(Path)) return "File";

            // Missing on disk: give a more specific hint
            var looksLikeFile = System.IO.Path.HasExtension(Path);
            return looksLikeFile ? "Missing file" : "Missing folder/path";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class WorkspaceGroup : INotifyPropertyChanged
{
    private string _name = "New Workspace";
    private string _color = "#4F8EF7";
    private bool _isExpanded = true;
    private string _description = "";
    private bool _pinned;
    private DateTime? _lastOpenedAt;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get => _name; set { _name = value; OnPropertyChanged(); } }
    public string Color { get => _color; set { _color = value; OnPropertyChanged(); } }
    public bool IsExpanded { get => _isExpanded; set { _isExpanded = value; OnPropertyChanged(); } }
    public string Description { get => _description; set { _description = value; OnPropertyChanged(); } }
    public bool Pinned { get => _pinned; set { _pinned = value; OnPropertyChanged(); OnPropertyChanged(nameof(PinnedLabel)); } }
    public DateTime? LastOpenedAt { get => _lastOpenedAt; set { _lastOpenedAt = value; OnPropertyChanged(); } }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public ObservableCollection<WorkspaceItem> Items { get; set; } = new();

    public string PinnedLabel => Pinned ? "Pinned" : "";

    public event PropertyChangedEventHandler? PropertyChanged;
    public void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class WorkspaceStore
{
    public int Version { get; set; } = 2;
    public string Theme { get; set; } = "Light"; // Light | Dark
    public bool StartupRegistered { get; set; } = false;
    public bool StartWithWindows { get; set; } = true;
    public bool MinimizeToTrayOnFocusLoss { get; set; } = true;
    public string Hotkey { get; set; } = "Win+Shift+E";
    public bool SetupCompleted { get; set; } = false;
    public string InstallPath { get; set; } = "";
    public ObservableCollection<WorkspaceGroup> Groups { get; set; } = new();
    public string? LastSelectedWorkspaceId { get; set; }
}

public class AppSettingsData
{
    public int Version { get; set; } = 1;
    public string Theme { get; set; } = "Light";
    public bool StartupRegistered { get; set; } = false;
    public bool StartWithWindows { get; set; } = true;
    public bool MinimizeToTrayOnFocusLoss { get; set; } = true;
    public string Hotkey { get; set; } = "Win+Shift+E";
    public bool SetupCompleted { get; set; } = false;
    public string InstallPath { get; set; } = "";
}







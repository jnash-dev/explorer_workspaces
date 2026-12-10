using System;
using System.IO;
using System.Linq;
using System.Windows;
using ExplorerWorkspaces.Models;
using ExplorerWorkspaces.Services;

namespace ExplorerWorkspaces;

public partial class App : System.Windows.Application
{
    public static string CurrentTheme { get; private set; } = "Light";

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, ex) =>
        {
            System.Windows.MessageBox.Show(
                "An unexpected error occurred:\n\n" + ex.Exception.Message,
                "Explorer Workspaces Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ex.Handled = true;
        };

        // Apply saved theme before showing UI.
        WorkspaceStore store;
        try
        {
            store = WorkspaceStorage.Load();
            ApplyTheme(store.Theme);
        }
        catch
        {
            store = new WorkspaceStore();
            ApplyTheme("Light");
        }

        // First startup: register per-user auto-start (runs at sign-in). A Windows SCM "service"
        // is not appropriate for an interactive tray/GUI app, so we register as a startup app instead.
        TryRegisterStartupOnce(store);

        base.OnStartup(e);

        var args = e.Args;
        if (args.Length > 0)
        {
            try
            {
                if (HandleCli(args))
                {
                    Shutdown();
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Command failed:\n\n" + ex.Message, "Explorer Workspaces",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    public static void ApplyTheme(string? theme)
    {
        var name = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Dark" : "Light";
        CurrentTheme = name;

        var dict = new ResourceDictionary
        {
            Source = new Uri($"/ExplorerWorkspaces;component/Themes/{name}.xaml", UriKind.Relative)
        };

        var merged = Current.Resources.MergedDictionaries;
        // Replace the first theme dictionary (we keep it at index 0).
        if (merged.Count > 0)
            merged[0] = dict;
        else
            merged.Add(dict);
    }

    private static bool HandleCli(string[] args)
    {
        string? addPath = null;
        string? workspaceName = null;
        string? openWorkspace = null;
        bool pick = false;

        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (string.Equals(a, "--add", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                addPath = args[++i];
            else if (string.Equals(a, "--add-pick", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                addPath = args[++i];
                pick = true;
            }
            else if (string.Equals(a, "--workspace", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                workspaceName = args[++i];
            else if (string.Equals(a, "--open-workspace", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                openWorkspace = args[++i];
            else if (string.Equals(a, "--pick", StringComparison.OrdinalIgnoreCase))
                pick = true;
            else if (!a.StartsWith("--", StringComparison.Ordinal) && addPath == null && openWorkspace == null)
            {
                addPath = a;
            }
        }

        if (!string.IsNullOrWhiteSpace(openWorkspace))
        {
            var store = WorkspaceStorage.Load();
            var group = store.Groups.FirstOrDefault(g => string.Equals(g.Name, openWorkspace, StringComparison.OrdinalIgnoreCase));
            if (group == null)
                throw new InvalidOperationException($"Workspace '{openWorkspace}' was not found.");

            var paths = group.Items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            ShellActions.OpenFoldersAsTabs(paths);
            return true;
        }

        if (!string.IsNullOrWhiteSpace(addPath))
        {
            addPath = addPath.Trim().Trim('"');
            var store = WorkspaceStorage.Load();

            WorkspaceGroup? group = null;
            if (pick && string.IsNullOrWhiteSpace(workspaceName))
            {
                var picker = new PickWorkspaceDialog(store.Groups, addPath);
                var result = picker.ShowDialog();
                if (result != true || picker.SelectedGroup == null)
                    return true;

                group = picker.SelectedGroup;
                if (!store.Groups.Contains(group))
                    store.Groups.Add(group);
            }
            else if (!string.IsNullOrWhiteSpace(workspaceName))
            {
                group = store.Groups.FirstOrDefault(g => string.Equals(g.Name, workspaceName, StringComparison.OrdinalIgnoreCase))
                    ?? new WorkspaceGroup { Name = workspaceName! };
                if (!store.Groups.Contains(group))
                    store.Groups.Add(group);
            }
            else
            {
                group = store.Groups.FirstOrDefault(g => string.Equals(g.Name, "Quick Captures", StringComparison.OrdinalIgnoreCase))
                    ?? new WorkspaceGroup { Name = "Quick Captures", Color = "#2EAD6D", Description = "Folders added from Explorer context menu" };
                if (!store.Groups.Contains(group))
                    store.Groups.Insert(0, group);
            }

            var full = addPath;
            try { full = Path.GetFullPath(addPath); } catch { }
            if (!group.Items.Any(i => string.Equals(i.Path, full, StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(name)) name = full;
                group.Items.Add(new WorkspaceItem { Name = name, Path = full, AddedAt = DateTime.Now });
                group.UpdatedAt = DateTime.Now;
                WorkspaceStorage.Save(store);
            }

            return true;
        }

        return false;
    }

    private static void TryRegisterStartupOnce(WorkspaceStore store)
    {
        try
        {
            // "First startup" behavior: register once by default. After that, respect user setting.
            if (!store.StartupRegistered && store.StartWithWindows)
            {
                var msg = ApplyStartupRegistration(true);
                store.StartupRegistered = true;
                store.StartWithWindows = msg.StartsWith("Start with Windows enabled", StringComparison.OrdinalIgnoreCase) || msg.StartsWith("Start with Windows already", StringComparison.OrdinalIgnoreCase);
                WorkspaceStorage.Save(store);
                return;
            }

            // If user has a preference saved, ensure registry matches (best-effort).
            ApplyStartupRegistration(store.StartWithWindows);
        }
        catch
        {
            // Best-effort; do not block app startup.
        }
    }

    public static string ApplyStartupRegistration(bool enable)
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                return "Start with Windows not changed (unknown executable path).";

            // Only register when running from a stable installed/built exe location (not temp dotnet host weirdness).
            if (!exePath.EndsWith("ExplorerWorkspaces.exe", StringComparison.OrdinalIgnoreCase))
                return "Start with Windows not changed (run the built ExplorerWorkspaces.exe to register).";

            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key == null) return "Start with Windows not changed (registry key unavailable).";

            const string name = "ExplorerWorkspaces";
            if (enable)
            {
                key.SetValue(name, $"\"{exePath}\"");
                return "Start with Windows enabled.";
            }
            else
            {
                if (key.GetValue(name) != null) key.DeleteValue(name, false);
                return "Start with Windows disabled.";
            }
        }
        catch (Exception ex)
        {
            return $"Start with Windows not changed ({ex.Message}).";
        }
    }
}



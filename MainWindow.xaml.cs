using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using ExplorerWorkspaces.Models;
using ExplorerWorkspaces.Services;
using WinForms = System.Windows.Forms;
using MessageBox = System.Windows.MessageBox;
using DataFormats = System.Windows.DataFormats;
using DragEventArgs = System.Windows.DragEventArgs;
using DragDropEffects = System.Windows.DragDropEffects;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace ExplorerWorkspaces;

public partial class MainWindow : Window
{
    private readonly WorkspaceStore _store;
    private WorkspaceGroup? _selected;
    private ICollectionView? _workspaceView;
    private WinForms.NotifyIcon? _tray;
    private System.Windows.Point _dragStartPoint;
    private WorkspaceItem? _dragItem;

    private static readonly string[] Palette = new[]
    {
        "#4F8EF7", "#E07A2F", "#2EAD6D", "#D94F6A", "#8B5CF6",
        "#0EA5A4", "#D4A017", "#64748B", "#E05BA0", "#3B82F6"
    };

    public MainWindow()
    {
        InitializeComponent();
        _store = WorkspaceStorage.Load();
        NormalizeStore(_store);

        _workspaceView = CollectionViewSource.GetDefaultView(_store.Groups);
        _workspaceView.Filter = WorkspaceFilter;
        // Manual ordering is the default so users can move workspaces up/down.
        WorkspaceList.ItemsSource = _workspaceView;

        DataPathText.Text = WorkspaceStorage.DataFile;
        RefreshWorkspaceCount();
        UpdateThemeButtonText();

        if (_store.Groups.Count > 0)
        {
            var last = _store.Groups.FirstOrDefault(g => g.Id == _store.LastSelectedWorkspaceId);
            WorkspaceList.SelectedItem = last ?? _store.Groups.First();
        }
        else
        {
            ShowDetail(null);
        }

        Closing += (_, _) => { SafeSave(); _tray?.Dispose(); _tray = null; };
        SetupTray();

        WorkspaceList.PreviewMouseRightButtonDown += (_, e) =>
        {
            var item = VisualUpwardSearch<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (item != null) item.IsSelected = true;
        };

        ItemsList.PreviewMouseRightButtonDown += (_, e) =>
        {
            var item = VisualUpwardSearch<System.Windows.Controls.ListViewItem>(e.OriginalSource as DependencyObject);
            if (item != null) item.IsSelected = true;
        };

        ItemsList.PreviewMouseLeftButtonDown += ItemsList_PreviewMouseLeftButtonDown;
        ItemsList.MouseMove += ItemsList_MouseMove;
        SourceInitialized += (_, _) => RegisterGlobalHotkey();
        Closed += (_, _) => UnregisterGlobalHotkey();
        Deactivated += Window_Deactivated;
    }

    private async void Window_Deactivated(object? sender, EventArgs e)
    {
        // Minimize to system tray when the app loses focus.
        // Delay slightly so focus transitions (e.g. opening owned dialogs) settle.
        await System.Threading.Tasks.Task.Delay(180);
        if (!_store.MinimizeToTrayOnFocusLoss) return;
        if (IsActive || !IsVisible) return;

        foreach (Window owned in OwnedWindows)
        {
            if (owned.IsVisible) return;
        }

        // Don't hide while a native dialog (Open/Save file) is active.
        if (NativeDialogsOpen()) return;

        Hide();
        Status($"Minimized to tray. Press {_activeHotkey.Display} to restore.");
    }

    private bool NativeDialogsOpen()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == hwnd) return false;
            GetWindowThreadProcessId(fg, out var fgPid);
            return fgPid == Environment.ProcessId;
        }
        catch { return false; }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int lpdwProcessId);

    private HwndSource? _hwndSource;
    private const int HotkeyId = 0xE001;
    private HotkeySetting _activeHotkey = HotkeySetting.Default;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private void RegisterGlobalHotkey()
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(handle);
            _hwndSource?.AddHook(WndProc);
            ApplyHotkeyFromSettings(showStatus: false);
        }
        catch { }
    }

    public bool ApplyHotkeyFromSettings(bool showStatus = true)
    {
        if (!HotkeySetting.TryParse(_store.Hotkey, out var hk) || hk == null)
            hk = HotkeySetting.Default;
        return ApplyHotkey(hk, showStatus);
    }

    public bool ApplyHotkey(HotkeySetting hk, bool showStatus = true)
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return false;
            UnregisterHotKey(handle, HotkeyId);
            var ok = RegisterHotKey(handle, HotkeyId, hk.Modifiers, hk.VirtualKey);
            if (ok)
            {
                _activeHotkey = hk;
                _store.Hotkey = hk.Display;
                if (showStatus) Status($"Hotkey set to {hk.Display}.");
            }
            else
            {
                // try to restore previous
                RegisterHotKey(handle, HotkeyId, _activeHotkey.Modifiers, _activeHotkey.VirtualKey);
                if (showStatus) Status($"Could not register hotkey {hk.Display}. It may be in use by Windows or another app.");
            }
            return ok;
        }
        catch
        {
            if (showStatus) Status("Failed to register hotkey.");
            return false;
        }
    }

    private void UnregisterGlobalHotkey()
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            UnregisterHotKey(handle, HotkeyId);
            _hwndSource?.RemoveHook(WndProc);
        }
        catch { }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_HOTKEY = 0x0312;
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            if (IsVisible && WindowState != WindowState.Minimized && IsActive)
            {
                // hide/minimize to get out of the way
                WindowState = WindowState.Minimized;
            }
            else
            {
                ShowAndActivate();
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static T? VisualUpwardSearch<T>(DependencyObject? source) where T : DependencyObject
    {
        while (source != null && source is not T)
            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        return source as T;
    }

    private void SetupTray()
    {
        try
        {
            _tray = new WinForms.NotifyIcon
            {
                Text = "Explorer Workspaces",
                Visible = true,
                Icon = LoadTrayIcon()
            };
            _tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowAndActivate);

            var menu = new WinForms.ContextMenuStrip();
            menu.Opening += (_, _) => RebuildTrayMenu(menu);
            _tray.ContextMenuStrip = menu;
        }
        catch { /* tray is optional */ }
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/assets/app.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo?.Stream != null)
            {
                using var s = streamInfo.Stream;
                // Prefer a small icon size for the notification area.
                return new System.Drawing.Icon(s, new System.Drawing.Size(32, 32));
            }
        }
        catch { }

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                var associated = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (associated != null) return associated;
            }
        }
        catch { }

        return System.Drawing.SystemIcons.Application;
    }

    private void ShowAndActivate()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void RebuildTrayMenu(WinForms.ContextMenuStrip menu)
    {
        menu.Items.Clear();
        var openItem = new WinForms.ToolStripMenuItem("Open Explorer Workspaces");
        openItem.Click += (_, _) => Dispatcher.Invoke(ShowAndActivate);
        menu.Items.Add(openItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());

        foreach (var g in _store.Groups.Take(12))
        {
            var ws = g;
            var label = (ws.Pinned ? "★ " : "") + ws.Name;
            var mi = new WinForms.ToolStripMenuItem(label);
            mi.Click += async (_, _) =>
            {
                var paths = ws.Items
                    .Where(i => string.Equals(i.Kind, "folder", StringComparison.OrdinalIgnoreCase) || Directory.Exists(i.Path))
                    .Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (paths.Count == 0) return;
                await RunOnStaThread(() => ShellActions.OpenFoldersAsTabs(paths));
                ws.LastOpenedAt = DateTime.Now;
                try { Dispatcher.Invoke(SafeSave); } catch { }
            };
            menu.Items.Add(mi);
        }

        menu.Items.Add(new WinForms.ToolStripSeparator());
        var exit = new WinForms.ToolStripMenuItem("Exit");
        exit.Click += (_, _) => Dispatcher.Invoke(Close);
        menu.Items.Add(exit);
    }

    private static void NormalizeStore(WorkspaceStore store)
    {
        foreach (var g in store.Groups)
        {
            foreach (var item in g.Items)
            {
                if (string.IsNullOrWhiteSpace(item.Kind)) item.Kind = "folder";
            }
        }
    }

    private bool WorkspaceFilter(object obj)
    {
        if (obj is not WorkspaceGroup g) return false;
        var q = WorkspaceSearchBox?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(q)) return true;
        return (g.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (g.Description?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private void WorkspaceSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _workspaceView?.Refresh();
    }

    private void SafeSave()
    {
        try
        {
            _store.LastSelectedWorkspaceId = _selected?.Id;
            WorkspaceStorage.Save(_store);
        }
        catch (Exception ex)
        {
            Status($"Save failed: {ex.Message}");
        }
    }

    private void Status(string message) => StatusText.Text = message;

    private void RefreshWorkspaceCount() => WorkspaceCountText.Text = _store.Groups.Count.ToString();

    private void ShowDetail(WorkspaceGroup? group)
    {
        _selected = group;
        if (group == null)
        {
            EmptyState.Visibility = Visibility.Visible;
            DetailPanel.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyState.Visibility = Visibility.Collapsed;
        DetailPanel.Visibility = Visibility.Visible;
        DetailName.Text = group.Name;
        DetailDescription.Text = string.IsNullOrWhiteSpace(group.Description)
            ? "No description. Tip: use this workspace to group folders, tools, and project locations you open together."
            : group.Description;
        DetailColorDot.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(group.Color));
        ItemsList.ItemsSource = group.Items;
        UpdateEmptyItemsHint();
    }

    private void UpdateEmptyItemsHint()
    {
        if (_selected == null) { EmptyItemsHint.Visibility = Visibility.Collapsed; return; }
        EmptyItemsHint.Visibility = _selected.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private WorkspaceGroup? Current => _selected;

    private void WorkspaceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowDetail(WorkspaceList.SelectedItem as WorkspaceGroup);
    }

    private void NewWorkspace_Click(object sender, RoutedEventArgs e)
    {
        var name = Prompt("New Workspace", "Workspace name:", "New Workspace");
        if (name == null) return;
        name = name.Trim();
        if (name.Length == 0) name = "New Workspace";

        var group = new WorkspaceGroup
        {
            Name = name,
            Color = Palette[_store.Groups.Count % Palette.Length]
        };
        _store.Groups.Add(group);
        RefreshWorkspaceCount();
        _workspaceView?.Refresh();
        WorkspaceList.SelectedItem = group;
        SafeSave();
        Status($"Created workspace '{group.Name}'.");
    }

    private void RenameWorkspace_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var name = Prompt("Rename Workspace", "Workspace name:", Current.Name);
        if (name == null) return;
        name = name.Trim();
        if (name.Length == 0) return;
        Current.Name = name;
        Current.UpdatedAt = DateTime.Now;
        DetailName.Text = name;
        _workspaceView?.Refresh();
        SafeSave();
        Status($"Renamed workspace to '{name}'.");
    }

    private void PinWorkspace_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        Current.Pinned = !Current.Pinned;
        Current.UpdatedAt = DateTime.Now;
        _workspaceView?.Refresh();
        SafeSave();
        Status(Current.Pinned ? $"Pinned '{Current.Name}'." : $"Unpinned '{Current.Name}'.");
    }

    private void ColorWorkspace_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var dlg = new ColorPickerDialog(Current.Color, $"Choose a color for the \"{Current.Name}\" workspace.") { Owner = this };
        if (dlg.ShowDialog() != true) return;
        Current.Color = dlg.SelectedHex;
        Current.UpdatedAt = DateTime.Now;
        DetailColorDot.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Current.Color));
        _workspaceView?.Refresh();
        SafeSave();
        Status("Workspace color updated.");
    }

    private void SetItemColor_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var item = SelectedItem;
        if (item == null) return;
        var dlg = new ColorPickerDialog(item.Color, $"Choose a color for \"{item.Name}\".") { Owner = this };
        if (dlg.ShowDialog() != true) return;
        item.Color = dlg.SelectedHex;
        Current.UpdatedAt = DateTime.Now;
        SafeSave();
        Status("Item color updated.");
    }

    private void DeleteWorkspace_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var result = MessageBox.Show(
            $"Delete workspace '{Current.Name}'?\n\nThis only removes the workspace group from this app. Your actual folders on disk are not deleted.",
            "Delete Workspace",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

        var name = Current.Name;
        var toDelete = Current;
        var list = _workspaceView?.Cast<WorkspaceGroup>().ToList() ?? _store.Groups.ToList();
        var idx = list.IndexOf(toDelete);
        _store.Groups.Remove(toDelete);
        RefreshWorkspaceCount();
        _workspaceView?.Refresh();
        SafeSave();

        var remaining = _workspaceView?.Cast<WorkspaceGroup>().ToList() ?? _store.Groups.ToList();
        if (remaining.Count > 0)
            WorkspaceList.SelectedItem = remaining[Math.Clamp(idx, 0, remaining.Count - 1)];
        else
            ShowDetail(null);

        Status($"Deleted workspace '{name}'.");
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) { Status("Select a workspace first."); return; }

        using var dlg = new WinForms.FolderBrowserDialog
        {
            Description = $"Select a folder to add to '{Current.Name}'",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };

        if (dlg.ShowDialog() != WinForms.DialogResult.OK) return;
        AddPathToCurrent(dlg.SelectedPath);
    }

    private void AddCurrentPath_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) { Status("Select a workspace first."); return; }
        var path = Prompt("Add Path", "Enter a folder or file path:", "");
        if (path == null) return;
        path = path.Trim().Trim('"');
        if (path.Length == 0) return;
        AddPathToCurrent(path);
    }

    private void AddPathToCurrent(string path)
    {
        if (Current == null) return;
        if (string.IsNullOrWhiteSpace(path)) return;

        var full = path;
        try { full = Path.GetFullPath(path); } catch { /* keep as-is */ }

        if (Current.Items.Any(i => string.Equals(i.Path, full, StringComparison.OrdinalIgnoreCase)))
        {
            Status("That path is already in this workspace.");
            return;
        }

        var name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(name)) name = full;

        Current.Items.Add(new WorkspaceItem
        {
            Name = name,
            Path = full,
            Kind = Directory.Exists(full) ? "folder" : "file",
            AddedAt = DateTime.Now
        });
        Current.UpdatedAt = DateTime.Now;
        UpdateEmptyItemsHint();
        _workspaceView?.Refresh();
        SafeSave();
        Status($"Added '{name}'.");
    }

    private void Snapshot_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) { Status("Select a workspace first."); return; }
        try
        {
            var open = ShellActions.GetOpenExplorerFolders();
            if (open.Count == 0)
            {
                Status("No open Explorer folders were found to snapshot.");
                return;
            }

            int added = 0;
            foreach (var path in open)
            {
                if (Current.Items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(name)) name = path;
                Current.Items.Add(new WorkspaceItem { Name = name, Path = path, Kind = "folder", AddedAt = DateTime.Now });
                added++;
            }

            Current.UpdatedAt = DateTime.Now;
            UpdateEmptyItemsHint();
            _workspaceView?.Refresh();
            SafeSave();
            Status(added > 0
                ? $"Snapshot added {added} open Explorer folder(s) to '{Current.Name}'."
                : "Snapshot found no new folders (all were already in this workspace).");
        }
        catch (Exception ex)
        {
            Status($"Snapshot failed: {ex.Message}");
        }
    }

    private void SnapshotTerminal_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) { Status("Select a workspace first."); return; }
        try
        {
            var tabs = TerminalTabCapture.GetOpenTabs();
            if (tabs.Count == 0)
            {
                Status("No open Windows Terminal tabs were found to snapshot.");
                return;
            }

            int added = 0;
            foreach (var tab in tabs)
            {
                bool duplicate = Current.Items.Any(i =>
                    string.Equals(i.Kind, "terminal-tab", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(i.Name, tab.Title, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(i.Path, tab.WorkingDirectory, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(i.Command, tab.Executable, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(i.Arguments, tab.Arguments, StringComparison.Ordinal));
                if (duplicate) continue;

                Current.Items.Add(new WorkspaceItem
                {
                    Name = tab.Title,
                    Path = tab.WorkingDirectory,
                    Kind = "terminal-tab",
                    Command = tab.Executable,
                    Arguments = tab.Arguments,
                    AddedAt = DateTime.Now
                });
                added++;
            }

            Current.UpdatedAt = DateTime.Now;
            UpdateEmptyItemsHint();
            _workspaceView?.Refresh();
            SafeSave();
            Status(added > 0
                ? $"Snapshot added {added} Windows Terminal tab(s) to '{Current.Name}'."
                : "Snapshot found no new terminal tabs (all were already in this workspace).");
        }
        catch (Exception ex)
        {
            Status($"Terminal tab snapshot failed: {ex.Message}");
        }
    }

    private void RelaunchTerminalTabs_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var tabs = Current.Items
            .Where(i => string.Equals(i.Kind, "terminal-tab", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (tabs.Count == 0)
        {
            Status("No terminal tabs in this workspace. Use 'Snapshot Terminal Tabs' first.");
            return;
        }

        int ok = 0;
        foreach (var tab in tabs)
        {
            try
            {
                ShellActions.OpenTerminalTab(tab.Path, tab.Command, tab.Arguments);
                ok++;
            }
            catch (Exception ex) { Status($"Failed to launch tab '{tab.Name}': {ex.Message}"); }
        }
        Status($"Relaunched {ok}/{tabs.Count} terminal tab(s).");
    }

    private async void OpenAll_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var paths = Current.Items
            .Where(i => string.Equals(i.Kind, "folder", StringComparison.OrdinalIgnoreCase) || Directory.Exists(i.Path))
            .Select(i => i.Path)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (paths.Count == 0) { Status("This workspace has no folders to open."); return; }

        try
        {
            Status("Opening workspace in Explorer tabs...");
            await RunOnStaThread(() => ShellActions.OpenFoldersAsTabs(paths));
            Current.LastOpenedAt = DateTime.Now;
            SafeSave();
            Status($"Opened {paths.Count} folder(s) in a single Explorer window (tabs).");
        }
        catch (Exception ex)
        {
            Status($"Failed to open workspace: {ex.Message}");
        }
    }

    private void OpenAllTerminal_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var target = SelectedItem ?? Current.Items.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.Path));
        if (target == null) { Status("This workspace has no items to open a terminal for."); return; }
        try
        {
            ShellActions.OpenInTerminal(target.Path);
            Status($"Opened terminal for '{target.Name}'.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Open Terminal Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ItemsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedItem();

    private void ItemsList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { OpenSelectedItem(); e.Handled = true; }
        else if (e.Key == Key.Delete) { RemoveSelectedItems(); e.Handled = true; }
    }

    private WorkspaceItem? SelectedItem => ItemsList.SelectedItem as WorkspaceItem;

    private void OpenSelectedItem()
    {
        var selected = ItemsList.SelectedItems.OfType<WorkspaceItem>().ToList();
        if (selected.Count == 0 && SelectedItem is WorkspaceItem single) selected.Add(single);
        if (selected.Count == 0) return;

        try
        {
            if (selected.Count > 1)
            {
                var folderPaths = selected
                    .Where(i => !string.Equals(i.Kind, "terminal-cmd", StringComparison.OrdinalIgnoreCase)
                             && !string.Equals(i.Kind, "command", StringComparison.OrdinalIgnoreCase)
                             && !string.Equals(i.Kind, "url", StringComparison.OrdinalIgnoreCase)
                             && !string.IsNullOrWhiteSpace(i.Path)
                             && (string.Equals(i.Kind, "folder", StringComparison.OrdinalIgnoreCase) || Directory.Exists(i.Path)))
                    .Select(i => i.Path)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var others = selected.Where(i => !folderPaths.Contains(i.Path ?? "", StringComparer.OrdinalIgnoreCase)).ToList();

                if (folderPaths.Count > 0)
                {
                    _ = RunOnStaThread(() => ShellActions.OpenFoldersAsTabs(folderPaths));
                    Status($"Opened {folderPaths.Count} folder(s) in one Explorer window.");
                }

                foreach (var item in others)
                    OpenWorkspaceItem(item);

                if (folderPaths.Count == 0 && others.Count > 0)
                    Status($"Opened {others.Count} item(s).");
                return;
            }

            var only = selected[0];
            OpenWorkspaceItem(only);
            Status($"Opened '{only.Name}'.");
        }
        catch (Exception ex)
        {
            var name = selected.Count == 1 ? selected[0].DisplayPath : $"{selected.Count} selected items";
            MessageBox.Show($"Could not open:\n{name}\n\n{ex.Message}", "Open Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void OpenWorkspaceItem(WorkspaceItem item)
    {
        if (string.Equals(item.Kind, "url", StringComparison.OrdinalIgnoreCase))
            ShellActions.OpenUrl(item.Path);
        else if (string.Equals(item.Kind, "terminal-cmd", StringComparison.OrdinalIgnoreCase))
            ShellActions.OpenTerminalCommand(item.Path, item.Command);
        else if (string.Equals(item.Kind, "terminal-tab", StringComparison.OrdinalIgnoreCase))
            ShellActions.OpenTerminalTab(item.Path, item.Command, item.Arguments);
        else if (string.Equals(item.Kind, "command", StringComparison.OrdinalIgnoreCase))
            ShellActions.RunCommand(item.Command, item.Arguments, ShellActions.ResolveDirectory(item.Path));
        else
            ShellActions.OpenInExplorer(item.Path);
    }

    private void AddAction_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) { Status("Select a workspace first."); return; }
        var dlg = new AddActionDialog { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultItem == null) return;
        Current.Items.Add(dlg.ResultItem);
        Current.UpdatedAt = DateTime.Now;
        UpdateEmptyItemsHint();
        _workspaceView?.Refresh();
        SafeSave();
        Status($"Added action '{dlg.ResultItem.Name}'.");
    }

    private void LaunchPresets_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var actions = Current.Items.Where(i =>
            string.Equals(i.Kind, "terminal-cmd", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(i.Kind, "terminal-tab", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(i.Kind, "command", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(i.Kind, "url", StringComparison.OrdinalIgnoreCase)).ToList();
        if (actions.Count == 0)
        {
            Status("No launch presets/actions in this workspace. Use 'Add Action' to create one.");
            return;
        }

        int ok = 0;
        foreach (var item in actions)
        {
            try { OpenWorkspaceItem(item); ok++; }
            catch (Exception ex) { Status($"Failed to launch '{item.Name}': {ex.Message}"); }
        }
        Status($"Launched {ok}/{actions.Count} preset(s).");
    }

    private void OpenItem_Click(object sender, RoutedEventArgs e) => OpenSelectedItem();

    private void RunSelectedAction_Click(object sender, RoutedEventArgs e) => OpenSelectedItem();

    private void OpenInExplorerOnly_Click(object sender, RoutedEventArgs e)
    {
        var selected = ItemsList.SelectedItems.OfType<WorkspaceItem>().ToList();
        if (selected.Count == 0 && SelectedItem is WorkspaceItem single) selected.Add(single);
        if (selected.Count == 0) return;
        try
        {
            var paths = selected
                .Select(i => i.Path)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (paths.Count == 0) { Status("Selected item(s) have no path to open in Explorer."); return; }

            if (paths.Count > 1)
            {
                _ = RunOnStaThread(() => ShellActions.OpenFoldersAsTabs(paths));
                Status($"Opened {paths.Count} folder(s) in one Explorer window.");
            }
            else
            {
                ShellActions.OpenInExplorer(paths[0]);
                Status($"Opened in Explorer: {paths[0]}");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Open in Explorer Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenItemTerminal_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem; if (item == null) return;
        try { ShellActions.OpenInTerminal(item.Path); Status($"Opened terminal for '{item.Name}'."); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Open Terminal Failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OpenItemVSCode_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem; if (item == null) return;
        try { ShellActions.OpenInVSCode(item.Path); Status($"Opened VS Code for '{item.Name}'."); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Open VS Code Failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void RevealItem_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem; if (item == null) return;
        try { ShellActions.RevealInExplorer(item.Path); Status($"Revealed '{item.Name}'."); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Reveal Failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem; if (item == null) return;
        try { System.Windows.Clipboard.SetText(item.Path); Status("Path copied to clipboard."); }
        catch (Exception ex) { Status($"Copy failed: {ex.Message}"); }
    }

    private void RenameItem_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var item = SelectedItem; if (item == null) return;
        var name = Prompt("Rename Item", "Display name:", item.Name);
        if (name == null) return;
        name = name.Trim();
        if (name.Length == 0) return;
        item.Name = name;
        Current.UpdatedAt = DateTime.Now;
        SafeSave();
        Status("Item renamed.");
    }

    private void EditItemAction_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null) return;
        var item = SelectedItem; if (item == null) return;
        var dlg = new AddActionDialog(item) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        // Refresh status-related bindings
        item.OnPropertyChanged(nameof(item.StatusText));
        item.OnPropertyChanged(nameof(item.DisplayPath));
        item.OnPropertyChanged(nameof(item.ExistsOnDisk));
        Current.UpdatedAt = DateTime.Now;
        SafeSave();
        Status($"Updated '{item.Name}'.");
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e) => RemoveSelectedItems();

    private void RemoveSelectedItems()
    {
        if (Current == null) return;
        var selected = ItemsList.SelectedItems.Cast<WorkspaceItem>().ToList();
        if (selected.Count == 0) return;
        foreach (var item in selected) Current.Items.Remove(item);
        Current.UpdatedAt = DateTime.Now;
        UpdateEmptyItemsHint();
        _workspaceView?.Refresh();
        SafeSave();
        Status($"Removed {selected.Count} item(s).");
    }

    private void ItemsList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        var row = VisualUpwardSearch<System.Windows.Controls.ListViewItem>(e.OriginalSource as DependencyObject);
        _dragItem = row?.DataContext as WorkspaceItem;
    }

    private void ItemsList_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem == null) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        // Only start internal drag if the source is still selected.
        if (ItemsList.SelectedItem is not WorkspaceItem selected || !ReferenceEquals(selected, _dragItem))
            return;

        DragDrop.DoDragDrop(ItemsList, new System.Windows.DataObject("ExplorerWorkspaceItem", _dragItem), DragDropEffects.Move);
    }

    private void ItemsList_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent("ExplorerWorkspaceItem"))
            e.Effects = DragDropEffects.Move;
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void ItemsList_Drop(object sender, DragEventArgs e)
    {
        if (Current == null) return;

        // Internal reorder
        if (e.Data.GetDataPresent("ExplorerWorkspaceItem") && e.Data.GetData("ExplorerWorkspaceItem") is WorkspaceItem dragged)
        {
            var targetRow = VisualUpwardSearch<System.Windows.Controls.ListViewItem>(e.OriginalSource as DependencyObject);
            var target = targetRow?.DataContext as WorkspaceItem;
            var oldIndex = Current.Items.IndexOf(dragged);
            if (oldIndex < 0) return;

            int newIndex = target != null ? Current.Items.IndexOf(target) : Current.Items.Count - 1;
            if (newIndex < 0) newIndex = Current.Items.Count - 1;

            // If dropping below midpoint of target, insert after.
            if (targetRow != null)
            {
                var pos = e.GetPosition(targetRow);
                if (pos.Y > targetRow.ActualHeight / 2) newIndex = Math.Min(newIndex + 1, Current.Items.Count - 1);
            }

            if (oldIndex != newIndex)
            {
                Current.Items.Move(oldIndex, newIndex);
                ItemsList.SelectedItem = dragged;
                Current.UpdatedAt = DateTime.Now;
                SafeSave();
                Status("Reordered item.");
            }
            e.Handled = true;
            return;
        }

        // External file drop
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        int added = 0;
        foreach (var p in paths)
        {
            if (Directory.Exists(p) || File.Exists(p))
            {
                var before = Current.Items.Count;
                AddPathToCurrent(p);
                if (Current.Items.Count > before) added++;
            }
        }
        if (added > 0) Status($"Added {added} item(s) via drag & drop.");
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export Workspaces",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            FileName = "explorer-workspaces.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            WorkspaceStorage.Save(_store);
            File.Copy(WorkspaceStorage.DataFile, dlg.FileName, overwrite: true);
            Status($"Exported to {dlg.FileName}");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Export failed:\n{ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import Workspaces",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var json = File.ReadAllText(dlg.FileName);
            var imported = System.Text.Json.JsonSerializer.Deserialize<WorkspaceStore>(json, new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true
            });
            if (imported == null || imported.Groups == null)
            {
                MessageBox.Show("The selected file doesn't look like a valid workspaces export.", "Import", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var result = MessageBox.Show(
                "Import workspaces?\n\nYes = Merge into existing workspaces\nNo = Replace existing workspaces\nCancel = Abort",
                "Import Mode",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Cancel) return;
            if (result == MessageBoxResult.No) _store.Groups.Clear();

            var existingIds = new HashSet<string>(_store.Groups.Select(g => g.Id));
            int added = 0;
            foreach (var g in imported.Groups)
            {
                if (string.IsNullOrWhiteSpace(g.Id)) g.Id = Guid.NewGuid().ToString("N");
                if (existingIds.Contains(g.Id)) continue;
                _store.Groups.Add(g);
                existingIds.Add(g.Id);
                added++;
            }

            RefreshWorkspaceCount();
            _workspaceView?.Refresh();
            if (_store.Groups.Count > 0 && WorkspaceList.SelectedItem == null)
                WorkspaceList.SelectedItem = _store.Groups.First();
            SafeSave();
            Status($"Import complete. Added {added} workspace(s).");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Import failed:\n{ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // --- Item reorder ---
    private void MoveItemUp_Click(object sender, RoutedEventArgs e) => MoveSelectedItem(-1);
    private void MoveItemDown_Click(object sender, RoutedEventArgs e) => MoveSelectedItem(1);

    private void MoveSelectedItem(int delta)
    {
        if (Current == null) return;
        var item = SelectedItem;
        if (item == null) return;
        var idx = Current.Items.IndexOf(item);
        if (idx < 0) return;
        var newIdx = idx + delta;
        if (newIdx < 0 || newIdx >= Current.Items.Count) return;
        Current.Items.Move(idx, newIdx);
        ItemsList.SelectedItem = item;
        Current.UpdatedAt = DateTime.Now;
        SafeSave();
        Status("Reordered item.");
    }

    // --- Workspace reorder ---
    private void MoveWorkspaceUp_Click(object sender, RoutedEventArgs e) => MoveSelectedWorkspace(-1);
    private void MoveWorkspaceDown_Click(object sender, RoutedEventArgs e) => MoveSelectedWorkspace(1);

    private void MoveSelectedWorkspace(int delta)
    {
        var ws = WorkspaceList.SelectedItem as WorkspaceGroup ?? Current;
        if (ws == null) return;
        var idx = _store.Groups.IndexOf(ws);
        if (idx < 0) return;
        var newIdx = idx + delta;
        if (newIdx < 0 || newIdx >= _store.Groups.Count) return;
        _store.Groups.Move(idx, newIdx);
        _workspaceView?.Refresh();
        WorkspaceList.SelectedItem = ws;
        SafeSave();
        Status("Reordered workspace.");
    }

    // --- Workspace context menu (uses selected workspace; right-click selects via UI) ---
    private WorkspaceGroup? ContextWorkspace => WorkspaceList.SelectedItem as WorkspaceGroup ?? Current;

    private void WorkspaceOpenAll_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        OpenAll_Click(sender, e);
    }

    private void WorkspaceSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        Snapshot_Click(sender, e);
    }

    private void WorkspaceSnapshotTerminal_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        SnapshotTerminal_Click(sender, e);
    }

    private void WorkspaceOpenTerminal_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        OpenAllTerminal_Click(sender, e);
    }

    private void WorkspaceRename_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        RenameWorkspace_Click(sender, e);
    }

    private void WorkspacePin_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        PinWorkspace_Click(sender, e);
    }

    private void WorkspaceColor_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        ColorWorkspace_Click(sender, e);
    }

    private void WorkspaceDuplicate_Click(object sender, RoutedEventArgs e)
    {
        var src = ContextWorkspace;
        if (src == null) return;
        var copy = new WorkspaceGroup
        {
            Name = src.Name + " (Copy)",
            Color = src.Color,
            Description = src.Description,
            Pinned = false,
            IsExpanded = true
        };
        foreach (var i in src.Items)
        {
            copy.Items.Add(new WorkspaceItem
            {
                Name = i.Name,
                Path = i.Path,
                Kind = i.Kind,
                Tags = i.Tags,
                Command = i.Command,
                Arguments = i.Arguments
            });
        }
        _store.Groups.Add(copy);
        RefreshWorkspaceCount();
        _workspaceView?.Refresh();
        WorkspaceList.SelectedItem = copy;
        SafeSave();
        Status($"Duplicated workspace '{src.Name}'.");
    }

    private void WorkspaceDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ContextWorkspace == null) return;
        WorkspaceList.SelectedItem = ContextWorkspace;
        DeleteWorkspace_Click(sender, e);
    }

    private void ToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        var next = string.Equals(App.CurrentTheme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";
        App.ApplyTheme(next);
        _store.Theme = next;
        SafeSave();
        UpdateThemeButtonText();
        Status($"Switched to {next.ToLower()} mode.");
    }

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new HelpDialog { Owner = this };
        dlg.ShowDialog();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsDialog(_store.StartWithWindows, _store.MinimizeToTrayOnFocusLoss, _store.Hotkey) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        _store.StartWithWindows = dlg.StartWithWindows;
        _store.MinimizeToTrayOnFocusLoss = dlg.MinimizeToTrayOnFocusLoss;
        _store.Hotkey = dlg.HotkeyText;

        // Apply startup registration.
        var startupMsg = App.ApplyStartupRegistration(_store.StartWithWindows);

        // Apply hotkey.
        if (!HotkeySetting.TryParse(_store.Hotkey, out var hk) || hk == null) hk = HotkeySetting.Default;
        var hotkeyOk = ApplyHotkey(hk, showStatus: false);
        if (hotkeyOk) _store.Hotkey = hk.Display;

        _store.StartupRegistered = _store.StartWithWindows; // keep legacy flag in sync
        SafeSave();

        var hotkeyMsg = hotkeyOk ? $"Hotkey: {_activeHotkey.Display}." : $"Hotkey '{hk.Display}' could not be registered (kept {_activeHotkey.Display}).";
        Status($"Settings saved. {startupMsg} {hotkeyMsg}");
    }

    private void UpdateThemeButtonText()
    {
        if (ThemeButtonText != null)
            ThemeButtonText.Text = string.Equals(App.CurrentTheme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Light mode" : "Dark mode";
    }

    private static System.Threading.Tasks.Task RunOnStaThread(Action action)
    {
        var tcs = new System.Threading.Tasks.TaskCompletionSource<object?>();
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                action();
                tcs.SetResult(null);
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        thread.IsBackground = true;
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    private string? Prompt(string title, string prompt, string defaultValue = "")
    {
        var dlg = new InputDialog(title, prompt, defaultValue) { Owner = this };
        return dlg.ShowDialog() == true ? dlg.ResultText : null;
    }
}






















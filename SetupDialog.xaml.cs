using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using WinForms = System.Windows.Forms;

namespace ExplorerWorkspaces;

public partial class SetupDialog : Window
{
    public string InstallPath { get; private set; } = "";
    public string HotkeyText { get; private set; } = "Win+Shift+E";
    public bool CreateDesktopShortcut { get; private set; } = true;
    public bool StartWithWindows { get; private set; } = true;

    public SetupDialog(string defaultInstallPath, string currentHotkey)
    {
        InitializeComponent();
        InstallPath = defaultInstallPath;
        InstallPathBox.Text = defaultInstallPath;
        HotkeyText = string.IsNullOrWhiteSpace(currentHotkey) ? "Win+Shift+E" : currentHotkey;
        HotkeyBox.Text = HotkeyText;
        HotkeyHintText.Text = "Current: " + HotkeyText;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new WinForms.FolderBrowserDialog
        {
            Description = "Choose install folder for Explorer Workspaces",
            UseDescriptionForTitle = true,
            SelectedPath = InstallPathBox.Text
        };
        if (dlg.ShowDialog() == WinForms.DialogResult.OK)
        {
            InstallPathBox.Text = dlg.SelectedPath;
        }
    }

    private void HotkeyBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { HotkeyHintText.Text = "Capture cancelled. Current: " + HotkeyText; return; }

        if (IsModifierKey(key))
        {
            HotkeyBox.Text = BuildModifierPreview();
            return;
        }

        var mods = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= ModifierKeys.Windows;
        if (!HotkeySetting.TryFromKeyboard(mods, key, out var hk) || hk == null)
        {
            HotkeyHintText.Text = "Please include at least one modifier (Win/Ctrl/Alt/Shift) and a non-modifier key.";
            return;
        }

        HotkeyText = hk.Display;
        HotkeyBox.Text = hk.Display;
        HotkeyHintText.Text = "Captured: " + hk.Display;
    }

    private static bool IsModifierKey(Key key)
    {
        return key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
               key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin;
    }

    private static string BuildModifierPreview()
    {
        var parts = new System.Collections.Generic.List<string>();
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) parts.Add("Win");
        if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl)) parts.Add("Ctrl");
        if (Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt)) parts.Add("Alt");
        if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift)) parts.Add("Shift");
        parts.Add("...");
        return string.Join("+", parts);
    }

    private void ResetHotkey_Click(object sender, RoutedEventArgs e)
    {
        HotkeyText = "Win+Shift+E";
        HotkeyBox.Text = HotkeyText;
        HotkeyHintText.Text = "Reset to default: Win+Shift+E";
    }

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        var path = InstallPathBox.Text.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(path))
        {
            System.Windows.MessageBox.Show(this, "Please choose an install location.", "Setup", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!HotkeySetting.TryParse(HotkeyText, out _))
        {
            System.Windows.MessageBox.Show(this, "Please choose a valid hotkey combination.", "Setup", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        InstallPath = path;
        CreateDesktopShortcut = DesktopShortcutBox.IsChecked == true;
        StartWithWindows = StartWithWindowsBox.IsChecked == true;
        DialogResult = true;
        Close();
    }
}

using System.Windows;
using System.Windows.Input;

namespace ExplorerWorkspaces;

public partial class SettingsDialog : Window
{
    public bool StartWithWindows { get; private set; }
    public bool MinimizeToTrayOnFocusLoss { get; private set; }
    public string HotkeyText { get; private set; }

    public SettingsDialog(bool startWithWindows, bool minimizeToTrayOnFocusLoss, string hotkeyText)
    {
        InitializeComponent();
        StartWithWindowsBox.IsChecked = startWithWindows;
        MinimizeOnFocusLossBox.IsChecked = minimizeToTrayOnFocusLoss;
        HotkeyText = string.IsNullOrWhiteSpace(hotkeyText) ? "Win+Shift+E" : hotkeyText;
        HotkeyBox.Text = HotkeyText;
        HotkeyHintText.Text = "Current: " + HotkeyText;
    }

    private void HotkeyBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Allow Escape to cancel capture (keep existing)
        if (key == Key.Escape)
        {
            HotkeyHintText.Text = "Capture cancelled. Current: " + HotkeyText;
            return;
        }

        // Ignore modifier-only presses (wait for a main key)
        if (IsModifierKey(key))
        {
            HotkeyBox.Text = BuildModifierPreview();
            return;
        }

        var mods = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
            mods |= ModifierKeys.Windows;

        if (!HotkeySetting.TryFromKeyboard(mods, key, out var hk) || hk == null)
        {
            HotkeyHintText.Text = "Please include at least one modifier (Win/Ctrl/Alt/Shift) and a non-modifier key.";
            return;
        }

        HotkeyText = hk.Display;
        HotkeyBox.Text = hk.Display;
        HotkeyHintText.Text = "Captured: " + hk.Display;
    }

    private void HotkeyBox_PreviewKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // If only modifiers were released and no combo was finalized, show preview
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (IsModifierKey(key) && !string.IsNullOrWhiteSpace(HotkeyText))
        {
            // keep last captured value shown
            if (HotkeyBox.Text != HotkeyText && !HotkeyBox.Text.Contains("+"))
                HotkeyBox.Text = HotkeyText;
        }
    }

    private static bool IsModifierKey(Key key)
    {
        return key == Key.LeftCtrl || key == Key.RightCtrl ||
               key == Key.LeftAlt || key == Key.RightAlt ||
               key == Key.LeftShift || key == Key.RightShift ||
               key == Key.LWin || key == Key.RWin;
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

    private void ClearHotkey_Click(object sender, RoutedEventArgs e)
    {
        HotkeyText = "Win+Shift+E";
        HotkeyBox.Text = HotkeyText;
        HotkeyHintText.Text = "Reset to default: Win+Shift+E";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!HotkeySetting.TryParse(HotkeyText, out _))
        {
            System.Windows.MessageBox.Show(this, "Please choose a valid hotkey combination.", "Settings", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        StartWithWindows = StartWithWindowsBox.IsChecked == true;
        MinimizeToTrayOnFocusLoss = MinimizeOnFocusLossBox.IsChecked == true;
        DialogResult = true;
        Close();
    }
}

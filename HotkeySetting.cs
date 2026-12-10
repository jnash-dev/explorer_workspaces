using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Input;

namespace ExplorerWorkspaces;

public sealed record HotkeySetting(uint Modifiers, uint VirtualKey, string Display)
{
    public static HotkeySetting Default { get; } = new(0x0008 | 0x0004, 0x45, "Win+Shift+E"); // MOD_WIN|MOD_SHIFT + E

    public static bool TryParse(string? text, out HotkeySetting? setting)
    {
        setting = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        uint mods = 0;
        Key? key = null;
        var displayParts = new List<string>();

        foreach (var raw in parts)
        {
            var p = raw.Trim();
            var upper = p.ToUpperInvariant();
            switch (upper)
            {
                case "WIN":
                case "WINDOWS":
                case "LWIN":
                case "RWIN":
                    mods |= 0x0008; displayParts.Add("Win"); break;
                case "CTRL":
                case "CONTROL":
                    mods |= 0x0002; displayParts.Add("Ctrl"); break;
                case "ALT":
                    mods |= 0x0001; displayParts.Add("Alt"); break;
                case "SHIFT":
                    mods |= 0x0004; displayParts.Add("Shift"); break;
                default:
                    if (!TryParseKey(p, out var parsedKey)) return false;
                    key = parsedKey;
                    break;
            }
        }

        if (key == null) return false;
        // Require at least one modifier to avoid stealing plain keys.
        if (mods == 0) return false;

        var vk = (uint)KeyInterop.VirtualKeyFromKey(key.Value);
        if (vk == 0) return false;

        displayParts.Add(DisplayKeyName(key.Value));
        setting = new HotkeySetting(mods, vk, string.Join("+", displayParts));
        return true;
    }

    public static string BuildDisplay(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        parts.Add(DisplayKeyName(key));
        return string.Join("+", parts);
    }

    public static bool TryFromKeyboard(ModifierKeys modifiers, Key key, out HotkeySetting? setting)
    {
        setting = null;
        key = key == Key.System ? key : key; // no-op
        // Ignore modifier-only presses
        if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.None)
            return false;

        uint mods = 0;
        if (modifiers.HasFlag(ModifierKeys.Windows)) mods |= 0x0008;
        if (modifiers.HasFlag(ModifierKeys.Control)) mods |= 0x0002;
        if (modifiers.HasFlag(ModifierKeys.Alt)) mods |= 0x0001;
        if (modifiers.HasFlag(ModifierKeys.Shift)) mods |= 0x0004;
        if (mods == 0) return false;

        var vk = (uint)KeyInterop.VirtualKeyFromKey(key == Key.System ? key : key);
        // Key.System uses SystemKey in WPF; handled by caller
        if (vk == 0) return false;

        setting = new HotkeySetting(mods, vk, BuildDisplay(modifiers, key));
        return true;
    }

    private static bool TryParseKey(string token, out Key key)
    {
        key = Key.None;
        token = token.Trim();
        if (token.Length == 1)
        {
            var c = char.ToUpperInvariant(token[0]);
            if (c >= 'A' && c <= 'Z') { key = (Key)Enum.Parse(typeof(Key), c.ToString()); return true; }
            if (c >= '0' && c <= '9') { key = (Key)Enum.Parse(typeof(Key), "D" + c); return true; }
        }

        if (token.StartsWith("F", StringComparison.OrdinalIgnoreCase) && int.TryParse(token[1..], out var f) && f >= 1 && f <= 24)
        {
            key = (Key)Enum.Parse(typeof(Key), "F" + f);
            return true;
        }

        return Enum.TryParse<Key>(token, true, out key) && key != Key.None;
    }

    private static string DisplayKeyName(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9) return ((int)key - (int)Key.D0).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Num" + ((int)key - (int)Key.NumPad0);
        return key switch
        {
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.OemQuestion => "/",
            Key.OemSemicolon => ";",
            Key.OemQuotes => "'",
            Key.OemOpenBrackets => "[",
            Key.OemCloseBrackets => "]",
            Key.OemPipe => "\\",
            Key.OemTilde => "`",
            Key.Space => "Space",
            Key.Escape => "Esc",
            _ => key.ToString().ToUpperInvariant().Length == 1 ? key.ToString().ToUpperInvariant() : key.ToString()
        };
    }
}

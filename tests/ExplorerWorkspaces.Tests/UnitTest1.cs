using ExplorerWorkspaces;
using ExplorerWorkspaces.Models;
using System.Windows.Input;

namespace ExplorerWorkspaces.Tests;

public class HotkeySettingTests
{
    [Fact]
    public void TryParse_DefaultCombo_Parses()
    {
        var ok = HotkeySetting.TryParse("Win+Shift+E", out var hk);
        Assert.True(ok);
        Assert.NotNull(hk);
        Assert.Equal("Win+Shift+E", hk!.Display);
        Assert.Equal((uint)KeyInterop.VirtualKeyFromKey(Key.E), hk.VirtualKey);
    }

    [Fact]
    public void TryParse_RequiresModifier_ReturnsFalse()
    {
        var ok = HotkeySetting.TryParse("E", out _);
        Assert.False(ok);
    }

    [Fact]
    public void BuildDisplay_IncludesModifiersAndKey()
    {
        var display = HotkeySetting.BuildDisplay(ModifierKeys.Control | ModifierKeys.Alt, Key.W);
        Assert.Equal("Ctrl+Alt+W", display);
    }
}

public class WorkspaceModelTests
{
    [Fact]
    public void WorkspaceItem_StatusText_MissingFolderPath()
    {
        var item = new WorkspaceItem { Kind = "folder", Path = @"C:\definitely-not-a-real-path-xyz" };
        Assert.Equal("Missing folder/path", item.StatusText);
    }

    [Fact]
    public void WorkspaceItem_StatusText_TerminalPresetMissingDir()
    {
        var item = new WorkspaceItem { Kind = "terminal-cmd", Path = @"C:\definitely-not-a-real-dir-xyz", Command = "npm run dev" };
        Assert.Equal("Terminal preset (missing dir)", item.StatusText);
    }
}

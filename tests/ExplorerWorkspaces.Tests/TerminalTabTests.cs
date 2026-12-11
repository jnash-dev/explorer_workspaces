using ExplorerWorkspaces.Models;
using ExplorerWorkspaces.Services;
using System.IO;

namespace ExplorerWorkspaces.Tests;

public class TerminalTabTests
{
    [Fact]
    public void SplitCommandLine_QuotedExecutableWithSpaces_ParsesExecutableAndArgs()
    {
        var (exe, args) = TerminalTabCapture.SplitCommandLine(
            "\"C:\\Program Files\\nodejs\\node.exe\" script.js --watch");
        Assert.Equal(@"C:\Program Files\nodejs\node.exe", exe);
        Assert.Equal("script.js --watch", args);
    }

    [Fact]
    public void SplitCommandLine_UnquotedExecutable_ParsesExecutableAndArgs()
    {
        var (exe, args) = TerminalTabCapture.SplitCommandLine("powershell.exe -NoExit -File build.ps1");
        Assert.Equal("powershell.exe", exe);
        Assert.Equal("-NoExit -File build.ps1", args);
    }

    [Fact]
    public void SplitCommandLine_NoArguments_ReturnsEmptyArgs()
    {
        var (exe, args) = TerminalTabCapture.SplitCommandLine("cmd.exe");
        Assert.Equal("cmd.exe", exe);
        Assert.Equal("", args);
    }

    [Fact]
    public void SplitCommandLine_EmptyInput_ReturnsEmpty()
    {
        var (exe, args) = TerminalTabCapture.SplitCommandLine("   ");
        Assert.Equal("", exe);
        Assert.Equal("", args);
    }

    [Fact]
    public void BuildTerminalTabArguments_IncludesWorkingDirAndQuotedExecutable()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ew-tab-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var args = ShellActions.BuildTerminalTabArguments(dir,
                @"C:\Program Files\PowerShell\7\pwsh.exe", "-NoLogo -NoProfile");
            Assert.Contains($"-d \"{dir}\"", args);
            Assert.Contains("-- \"C:\\Program Files\\PowerShell\\7\\pwsh.exe\" -NoLogo -NoProfile", args);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void BuildTerminalTabArguments_DefaultsToPowerShell_WhenExecutableMissing()
    {
        var args = ShellActions.BuildTerminalTabArguments("", "", "");
        Assert.Contains("-- \"powershell.exe\"", args);
    }

    [Fact]
    public void WorkspaceItem_TerminalTabStatus_ReflectsExecutableAndDirectory()
    {
        var noExe = new WorkspaceItem { Kind = "terminal-tab", Path = @"C:\Windows" };
        Assert.Equal("Terminal tab (no executable)", noExe.StatusText);

        var ok = new WorkspaceItem
        {
            Kind = "terminal-tab",
            Path = Path.GetTempPath(),
            Command = "powershell.exe"
        };
        Assert.Equal("Terminal tab", ok.StatusText);
    }
}

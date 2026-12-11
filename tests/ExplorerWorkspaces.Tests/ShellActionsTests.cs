using ExplorerWorkspaces.Services;
using System.IO;

namespace ExplorerWorkspaces.Tests;

public class ShellActionsTests
{
    private static string CreateTempDirWithFile(string fileName)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ew-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, fileName), "");
        return dir;
    }

    [Fact]
    public void BuildTerminalCommand_LocalExe_UsesExplicitRelativePath()
    {
        var dir = CreateTempDirWithFile("CastleMinerZ.exe");
        try
        {
            var ps = ShellActions.BuildTerminalCommand(dir, "CastleMinerZ.exe");
            Assert.Contains("& \".\\CastleMinerZ.exe\"", ps);
            Assert.DoesNotContain("; CastleMinerZ.exe", ps);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void BuildTerminalCommand_LocalExeWithArguments_PreservesArguments()
    {
        var dir = CreateTempDirWithFile("CastleMinerZ.exe");
        try
        {
            var ps = ShellActions.BuildTerminalCommand(dir, "CastleMinerZ.exe --windowed -f");
            Assert.Contains("& \".\\CastleMinerZ.exe\" --windowed -f", ps);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void BuildTerminalCommand_QuotedLocalExe_UsesCallOperator()
    {
        var dir = CreateTempDirWithFile("My Game.exe");
        try
        {
            var ps = ShellActions.BuildTerminalCommand(dir, "\"My Game.exe\" --play");
            Assert.Contains("& \".\\My Game.exe\" --play", ps);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void BuildTerminalCommand_PathCommand_IsLeftUnchanged()
    {
        var dir = CreateTempDirWithFile("CastleMinerZ.exe");
        try
        {
            var ps = ShellActions.BuildTerminalCommand(dir, "npm run dev");
            Assert.EndsWith("; npm run dev", ps);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void BuildTerminalCommand_AlreadyRelativePath_IsLeftUnchanged()
    {
        var dir = CreateTempDirWithFile("CastleMinerZ.exe");
        try
        {
            var ps = ShellActions.BuildTerminalCommand(dir, ".\\CastleMinerZ.exe");
            Assert.EndsWith("; .\\CastleMinerZ.exe", ps);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void BuildTerminalCommand_ExtensionlessLocalExe_UsesExplicitRelativePath()
    {
        var dir = CreateTempDirWithFile("tool.exe");
        try
        {
            var ps = ShellActions.BuildTerminalCommand(dir, "tool --flag");
            Assert.Contains("& \".\\tool.exe\" --flag", ps);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void ResolveExecutablePath_BareNameInWorkingDir_ReturnsFullPath()
    {
        var dir = CreateTempDirWithFile("CastleMinerZ.exe");
        try
        {
            Assert.Equal(Path.Combine(dir, "CastleMinerZ.exe"),
                ShellActions.ResolveExecutablePath("CastleMinerZ.exe", dir));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void ResolveExecutablePath_PathCommand_IsLeftUnchanged()
    {
        var dir = CreateTempDirWithFile("CastleMinerZ.exe");
        try
        {
            Assert.Equal("npm", ShellActions.ResolveExecutablePath("npm", dir));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace ExplorerWorkspaces.Services;

public static class ShellActions
{
    public static void OpenInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        // If it's a file, open its parent and select it.
        if (File.Exists(path))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true
            });
            return;
        }

        // Directory or unknown path - let explorer handle it (it will show an error if missing).
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{path}\"",
            UseShellExecute = true
        });
    }

    public static void RevealInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (File.Exists(path) || Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true
            });
        }
        else
        {
            OpenInExplorer(Path.GetDirectoryName(path) ?? path);
        }
    }

    public static void OpenInTerminal(string path)
    {
        var dir = ResolveDirectory(path);
        if (dir == null) return;
        var dirForArg = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (dirForArg.Length == 2 && dirForArg[1] == ':') dirForArg += Path.DirectorySeparatorChar;
        try
        {
            // Prefer Windows Terminal if available.
            Process.Start(new ProcessStartInfo
            {
                FileName = "wt.exe",
                Arguments = $"-d \"{dirForArg}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoExit -Command \"Set-Location -LiteralPath '{dir.Replace("'", "''")}'\"",
                UseShellExecute = true
            });
        }
    }

    public static void OpenInVSCode(string path)
    {
        var target = path;
        if (string.IsNullOrWhiteSpace(target)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "code",
                Arguments = $"\"{target}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // Fall back to code.cmd / common install? Just surface via explorer as last resort.
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c code \"{target}\"",
                UseShellExecute = true,
                CreateNoWindow = true
            });
        }
    }

    // Windows PowerShell does not search the current directory for commands, and ShellExecute
    // does not search the supplied working directory for the program itself. A preset that stores
    // a bare name such as "CastleMinerZ.exe" therefore needs an explicit path/relative prefix.
    private static readonly string[] ExecutableExtensions = { ".exe", ".bat", ".cmd", ".ps1", ".com" };

    /// <summary>
    /// Resolves a bare program name against a working directory so ShellExecute can find it.
    /// Names that already contain a path or PowerShell syntax are returned unchanged.
    /// </summary>
    public static string ResolveExecutablePath(string command, string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(command)) return command;
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory)) return command;

        var name = command.Trim();
        if (name.Length >= 2 && name[0] == '"' && name[^1] == '"')
            name = name.Substring(1, name.Length - 2).Trim();
        if (string.IsNullOrWhiteSpace(name)) return command;

        // Only bare file names are ambiguous. Paths, drives, wildcards and PowerShell
        // operators must be left alone.
        if (name[0] == '.' || name.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '&', '|', ';', '$', '(', ')' }) >= 0)
            return command;

        var direct = Path.Combine(workingDirectory, name);
        if (File.Exists(direct)) return direct;

        if (!Path.HasExtension(name))
        {
            foreach (var ext in ExecutableExtensions)
            {
                var candidate = Path.Combine(workingDirectory, name + ext);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return command;
    }

    /// <summary>
    /// Builds the PowerShell command text for a terminal preset: set the working directory,
    /// then run the saved command. A bare executable/script name that exists in that directory
    /// is rewritten to an explicit ".\name" invocation using the call operator, because
    /// Windows PowerShell does not load commands from the current location by default.
    /// </summary>
    public static string BuildTerminalCommand(string workingDirectory, string command)
    {
        var dir = string.IsNullOrWhiteSpace(workingDirectory)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : workingDirectory.Trim().Trim('"');
        try { dir = Path.GetFullPath(dir); } catch { /* keep the path as supplied */ }

        var location = $"Set-Location -LiteralPath '{dir.Replace("'", "''")}'";
        return string.IsNullOrWhiteSpace(command)
            ? location
            : $"{location}; {RewriteLocalExecutable(dir, command.Trim())}";
    }

    private static string RewriteLocalExecutable(string directory, string command)
    {
        var trimmed = command.TrimStart();
        if (trimmed.Length == 0) return command;

        // Explicit call operator, variables and expressions are already unambiguous.
        if (trimmed[0] == '&' || trimmed[0] == '$' || trimmed[0] == '(') return command;

        var (token, end) = ReadFirstToken(trimmed);
        if (string.IsNullOrEmpty(token)) return command;
        if (token[0] == '.' ||
            token.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '&', '|', ';', '$', '(', ')', '[', ']', '{', '}', '<', '>' }) >= 0)
            return command; // already a path or PowerShell syntax

        var name = FindLocalExecutable(directory, token);
        if (name == null) return command;

        // "&" makes a quoted path executable and handles spaces in the file name.
        var literal = ".\\" + name.Replace("`", "``");
        return $"& \"{literal}\"" + trimmed.Substring(end);
    }

    private static string? FindLocalExecutable(string directory, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (File.Exists(Path.Combine(directory, name))) return name;

        if (!Path.HasExtension(name))
        {
            foreach (var ext in ExecutableExtensions)
                if (File.Exists(Path.Combine(directory, name + ext))) return name + ext;
        }
        return null;
    }

    private static (string Token, int End) ReadFirstToken(string s)
    {
        int i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        if (i >= s.Length) return ("", i);

        if (s[i] == '"' || s[i] == '\'')
        {
            var quote = s[i++];
            var start = i;
            while (i < s.Length && s[i] != quote) i++;
            var token = s.Substring(start, i - start);
            if (i < s.Length) i++; // consume closing quote
            return (token, i);
        }

        var startOfToken = i;
        while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
        return (s.Substring(startOfToken, i - startOfToken), i);
    }

    public static void RunCommand(string command, string? arguments = null, string? workingDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        var psi = new ProcessStartInfo
        {
            FileName = ResolveExecutablePath(command, workingDirectory),
            Arguments = arguments ?? "",
            UseShellExecute = true
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            psi.WorkingDirectory = workingDirectory;
        Process.Start(psi);
    }

    public static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }

    public static void OpenTerminalCommand(string workingDirectory, string command)
    {
        var dir = ResolveDirectory(workingDirectory) ?? workingDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        dir = Path.GetFullPath(dir.Trim().Trim('"'));
        // Avoid trailing backslash-before-quote parsing issues in Windows command lines.
        var dirForArg = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (dirForArg.Length == 2 && dirForArg[1] == ':') dirForArg += Path.DirectorySeparatorChar; // keep "C:\" rooted

        // Build a PowerShell command that always sets location first (belt-and-suspenders with wt -d).
        // Local executables are given an explicit ".\" prefix so PowerShell can find them.
        var psInner = BuildTerminalCommand(dir, command);

        // Encode as -EncodedCommand to avoid fragile nested quoting through wt/cmd parsing.
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(psInner));

        try
        {
            // -w 0 targets current WT window (creates one if needed). -d also sets starting dir.
            var args = $"-w 0 nt -d \"{dirForArg}\" -- powershell.exe -NoExit -EncodedCommand {encoded}";
            Process.Start(new ProcessStartInfo
            {
                FileName = "wt.exe",
                Arguments = args,
                UseShellExecute = true
            });
            return;
        }
        catch
        {
            // Fallback: open a normal PowerShell window.
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoExit -EncodedCommand {encoded}",
                UseShellExecute = true
            });
        }
    }

    public static string? ResolveDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Directory.Exists(path)) return Path.GetFullPath(path);
        if (File.Exists(path)) return Path.GetDirectoryName(Path.GetFullPath(path));
        // if it doesn't exist, still try parent
        try
        {
            var full = Path.GetFullPath(path);
            var parent = Path.GetDirectoryName(full);
            return Directory.Exists(parent) ? parent : null;
        }
        catch { return null; }
    }

    public static IReadOnlyList<string> GetOpenExplorerFolders()
    {
        var results = new List<string>();
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType == null) return results;
            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                foreach (var w in shell.Windows())
                {
                    try
                    {
                        string fullName = (string?)w.FullName ?? "";
                        if (!fullName.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string loc = GetLocationUrl(w);
                        var path = NormalizeForCompare(loc);
                        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                            results.Add(path);
                    }
                    catch { }
                    finally { try { Marshal.FinalReleaseComObject(w); } catch { } }
                }
            }
            finally { try { Marshal.FinalReleaseComObject(shell); } catch { } }
        }
        catch { }
        return results.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Opens multiple folders in a single Explorer window as tabs (Windows 11).
    /// Falls back to normal open behavior if tab creation cannot be confirmed.
    /// </summary>
    public static void OpenFoldersAsTabs(IReadOnlyList<string> paths)
    {
        var dirs = paths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .ToList();
        if (dirs.Count == 0) return;

        // Single item: just open normally.
        if (dirs.Count == 1)
        {
            OpenInExplorer(dirs[0]);
            return;
        }

        // Open the first folder in a new Explorer window.
        var first = dirs[0];
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/n,\"{first}\"",
            UseShellExecute = true
        });

        // Find the window that opened for the first folder.
        var hwnd = WaitForExplorerWindow(first, TimeSpan.FromSeconds(3));
        if (hwnd == IntPtr.Zero)
        {
            // Couldn't find the window; fall back to opening remaining as normal (best effort).
            foreach (var p in dirs.Skip(1))
            {
                try { OpenInExplorer(p); } catch { }
                Thread.Sleep(80);
            }
            return;
        }

        for (int i = 1; i < dirs.Count; i++)
        {
            try
            {
                OpenFolderInTab(hwnd, dirs[i]);
            }
            catch
            {
                // Fallback: open normally (may create a window, but better than losing the folder).
                try { OpenInExplorer(dirs[i]); } catch { }
            }
        }
    }

    private static void OpenFolderInTab(IntPtr hwnd, string path)
    {
        // Strategy: bring the Explorer window to foreground, send Ctrl+T to create a new tab,
        // then locate the newly created tab via ShellWindows (same HWND) and navigate it to the path.
        // This uses the Win11 Explorer tab UI. It's best-effort and falls back to normal open on failure.
        var before = GetTabsForWindow(hwnd);
        var beforeCount = before.Count;
        var beforeLocations = before.Select(t => GetLocationUrl(t)).ToList();
        foreach (var t in before) { try { Marshal.FinalReleaseComObject(t); } catch { } }

        BringToForeground(hwnd);
        Thread.Sleep(40);
        SendCtrlT();

        // Wait for a new tab to appear.
        dynamic? newTab = null;
        for (int i = 0; i < 40; i++)
        {
            Thread.Sleep(40);
            var after = GetTabsForWindow(hwnd);
            if (after.Count > beforeCount)
            {
                // Prefer an empty/home location tab (typical for a freshly created tab).
                newTab = after.FirstOrDefault(t => IsEmptyLocation(GetLocationUrl(t)));
                // Otherwise pick a tab whose location wasn't present before (by value) as a fallback.
                if (newTab == null)
                {
                    newTab = after.FirstOrDefault(t =>
                    {
                        var loc = GetLocationUrl(t);
                        return !beforeLocations.Any(b => string.Equals(b, loc, StringComparison.OrdinalIgnoreCase));
                    });
                }
                // If still ambiguous, just take the last one.
                if (newTab == null) newTab = after.LastOrDefault();

                foreach (var t in after)
                {
                    if (!ReferenceEquals(t, newTab)) { try { Marshal.FinalReleaseComObject(t); } catch { } }
                }
                break;
            }
            else
            {
                foreach (var t in after) { try { Marshal.FinalReleaseComObject(t); } catch { } }
            }
        }

        if (newTab != null)
        {
            NavigateTab(newTab, path); // NavigateTab releases newTab
            return;
        }

        // Fallback: if we couldn't confirm a new tab, open normally.
        OpenInExplorer(path);
    }

    private static IntPtr WaitForExplorerWindow(string path, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        var target = NormalizeForCompare(path);
        while (sw.Elapsed < timeout)
        {
            try
            {
                var shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return IntPtr.Zero;
                dynamic shell = Activator.CreateInstance(shellType)!;
                try
                {
                    foreach (var w in shell.Windows())
                    {
                        try
                        {
                            string fullName = (string?)w.FullName ?? "";
                            if (!fullName.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase))
                                continue;
                            string loc = NormalizeForCompare(GetLocationUrl(w));
                            if (string.Equals(loc, target, StringComparison.OrdinalIgnoreCase))
                                return new IntPtr((long)w.HWND);
                        }
                        catch { }
                        finally { try { Marshal.FinalReleaseComObject(w); } catch { } }
                    }
                }
                finally { try { Marshal.FinalReleaseComObject(shell); } catch { } }
            }
            catch { }
            Thread.Sleep(50);
        }

        // Fallback: return the foreground Explorer window if any.
        var fg = GetForegroundWindow();
        if (fg != IntPtr.Zero && IsExplorerWindow(fg))
            return fg;
        return IntPtr.Zero;
    }

    private static List<dynamic> GetTabsForWindow(IntPtr hwnd)
    {
        var list = new List<dynamic>();
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType == null) return list;
            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                foreach (var w in shell.Windows())
                {
                    try
                    {
                        string fullName = (string?)w.FullName ?? "";
                        if (!fullName.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            try { Marshal.FinalReleaseComObject(w); } catch { }
                            continue;
                        }
                        var wHwnd = new IntPtr((long)w.HWND);
                        if (wHwnd == hwnd)
                        {
                            list.Add(w); // caller will release
                        }
                        else
                        {
                            try { Marshal.FinalReleaseComObject(w); } catch { }
                        }
                    }
                    catch
                    {
                        try { Marshal.FinalReleaseComObject(w); } catch { }
                    }
                }
            }
            finally { try { Marshal.FinalReleaseComObject(shell); } catch { } }
        }
        catch { }
        return list;
    }

    private static void NavigateTab(dynamic tab, string path)
    {
        try
        {
            tab.Navigate2(path);
        }
        finally
        {
            try { Marshal.FinalReleaseComObject(tab); } catch { }
        }
    }

    private static string GetLocationUrl(dynamic w)
    {
        try { return (string?)w.LocationURL ?? ""; } catch { return ""; }
    }

    private static bool IsEmptyLocation(string locationUrl)
    {
        if (string.IsNullOrWhiteSpace(locationUrl)) return true;
        if (locationUrl.Contains("about:blank", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string NormalizeForCompare(string pathOrUrl)
    {
        if (string.IsNullOrWhiteSpace(pathOrUrl)) return "";
        string s = pathOrUrl.Trim();
        try
        {
            if (s.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                s = new Uri(s).LocalPath;
            }
        }
        catch { }
        s = s.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        try { s = Path.GetFullPath(s); } catch { }
        return s;
    }

    private static bool SameComObject(dynamic a, dynamic b)
    {
        try { if (ReferenceEquals(a, b)) return true; } catch { }
        try
        {
            string la = GetLocationUrl(a);
            string lb = GetLocationUrl(b);
            IntPtr ha = new IntPtr((long)a.HWND);
            IntPtr hb = new IntPtr((long)b.HWND);
            return ha == hb && string.Equals(la, lb, StringComparison.OrdinalIgnoreCase) && !IsEmptyLocation(la);
        }
        catch { return false; }
    }

    private static void BringToForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        ShowWindow(hwnd, SW_RESTORE);
        SetForegroundWindow(hwnd);
    }

    private static bool IsExplorerWindow(IntPtr hwnd)
    {
        try
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static void SendCtrlT()
    {
        var inputs = new INPUT[4];
        inputs[0] = KeyDown(VK_CONTROL);
        inputs[1] = KeyDown(VK_T);
        inputs[2] = KeyUp(VK_T);
        inputs[3] = KeyUp(VK_CONTROL);
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static INPUT KeyDown(ushort vk) => new INPUT
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = 0, time = 0, dwExtraInfo = IntPtr.Zero } }
    };

    private static INPUT KeyUp(ushort vk) => new INPUT
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = KEYEVENTF_KEYUP, time = 0, dwExtraInfo = IntPtr.Zero } }
    };

    private const int SW_RESTORE = 9;
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_T = 0x54;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion U; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT { public uint uMsg; public ushort wParamL; public ushort wParamH; }
}




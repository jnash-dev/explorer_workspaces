using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace ExplorerWorkspaces.Services;

/// <summary>A captured Windows Terminal tab, with whatever the live shell exposes pre-filled.</summary>
public sealed record TerminalTabInfo(string Title, string WorkingDirectory, string Executable, string Arguments);

/// <summary>
/// Enumerates open Windows Terminal tabs the same way Explorer tabs are snapshotted: via UI
/// Automation for the tab list, plus the shell process behind each tab for its working directory
/// and command line. Everything is best-effort — inaccessible (elevated) windows are skipped and
/// missing details are left blank so the user can fill them in with Edit.
/// </summary>
public static class TerminalTabCapture
{
    private const string TerminalWindowClass = "CASCADIA_HOSTING_WINDOW_CLASS";

    public static IReadOnlyList<TerminalTabInfo> GetOpenTabs()
    {
        var result = new List<TerminalTabInfo>();
        AutomationElementCollection windows;
        try
        {
            windows = AutomationElement.RootElement.FindAll(
                TreeScope.Children,
                new PropertyCondition(AutomationElement.ClassNameProperty, TerminalWindowClass));
        }
        catch { return result; }

        foreach (AutomationElement window in windows)
        {
            var titles = new List<string>();
            try
            {
                var items = window.FindAll(
                    TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                foreach (AutomationElement item in items)
                {
                    var title = item.Current.Name;
                    if (!string.IsNullOrWhiteSpace(title) && title != "Close Tab")
                        titles.Add(title);
                }
            }
            catch
            {
                // Elevated terminal windows cannot be inspected by a non-elevated process.
                continue;
            }

            if (titles.Count == 0) continue;

            int windowPid = window.Current.ProcessId;
            var shells = new List<Process>();
            try
            {
                shells = Process.GetProcesses()
                    .Where(p =>
                    {
                        var name = p.ProcessName;
                        return GetParentProcessId(p.Id) == windowPid &&
                               !name.Equals("OpenConsole", StringComparison.OrdinalIgnoreCase) &&
                               !name.Equals("conhost", StringComparison.OrdinalIgnoreCase);
                    })
                    .OrderBy(p => { try { return p.StartTime; } catch { return DateTime.MaxValue; } })
                    .ToList();

                for (int i = 0; i < titles.Count; i++)
                {
                    string dir = "", exe = "", args = "";
                    if (i < shells.Count)
                    {
                        var (d, commandLine) = ReadProcessInfo(shells[i].Id);
                        dir = d ?? "";
                        (exe, args) = SplitCommandLine(commandLine ?? "");
                    }
                    result.Add(new TerminalTabInfo(titles[i], dir, exe, args));
                }
            }
            catch { /* keep whatever titles we already captured */ }
            finally
            {
                foreach (var p in shells) { try { p.Dispose(); } catch { } }
            }
        }
        return result;
    }

    /// <summary>Splits a Windows command line into its executable and the remaining arguments.</summary>
    public static (string Executable, string Arguments) SplitCommandLine(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return ("", "");
        var s = commandLine.TrimStart();
        string executable;
        int i;
        if (s[0] == '"')
        {
            int end = s.IndexOf('"', 1);
            if (end > 1) { executable = s.Substring(1, end - 1); i = end + 1; }
            else { executable = s.Substring(1); i = s.Length; }
        }
        else
        {
            int end = s.IndexOf(' ');
            if (end < 0) { executable = s; i = s.Length; }
            else { executable = s.Substring(0, end); i = end; }
        }
        return (executable, i < s.Length ? s.Substring(i).Trim() : "");
    }

    // --- Best-effort process introspection -------------------------------------------------

    private readonly record struct MemoryLayout(int PebOffset, int PointerSize, int ParametersOffset, int CwdOffset, int CommandLineOffset);

    // x64 is the primary target; the PEB pointer is read from the ProcessBasicInformation
    // buffer at offset 16 on current builds (offset 8 is kept as a fallback). WOW64 is attempted
    // with its narrower layout.
    private static readonly MemoryLayout[] Layouts =
    {
        new(16, 8, 0x20, 0x38, 0x70),
        new(8, 8, 0x20, 0x38, 0x70),
        new(4, 4, 0x10, 0x24, 0x40),
        new(8, 4, 0x10, 0x24, 0x40),
    };

    private static (string? Directory, string? CommandLine) ReadProcessInfo(int pid)
    {
        var handle = Native.OpenProcess(0x0410, false, pid); // QUERY_INFORMATION | VM_READ
        if (handle == IntPtr.Zero) return (null, null);
        try
        {
            var basic = new byte[64];
            if (Native.NtQueryInformationProcess(handle, 0, basic, basic.Length, out _) != 0)
                return (null, null);

            foreach (var layout in Layouts)
            {
                if (!TryReadPointer(handle, basic, layout.PebOffset, layout.PointerSize, out long peb)) continue;
                if (!TryReadPointerValue(handle, peb + layout.ParametersOffset, layout.PointerSize, out long parameters)) continue;

                var dir = ReadUnicodeString(handle, parameters + layout.CwdOffset, layout.PointerSize);
                if (string.IsNullOrWhiteSpace(dir) || !dir.Contains('\\')) continue;
                var commandLine = ReadUnicodeString(handle, parameters + layout.CommandLineOffset, layout.PointerSize);
                return (dir, commandLine);
            }
            return (null, null);
        }
        catch { return (null, null); }
        finally { Native.CloseHandle(handle); }
    }

    private static int GetParentProcessId(int pid)
    {
        var handle = Native.OpenProcess(0x0400, false, pid); // PROCESS_QUERY_INFORMATION
        if (handle == IntPtr.Zero) return 0;
        try
        {
            var basic = new byte[64];
            if (Native.NtQueryInformationProcess(handle, 0, basic, basic.Length, out _) != 0) return 0;
            if (BitConverter.ToInt64(basic, 40) == pid) return (int)BitConverter.ToInt64(basic, 48);
            if (BitConverter.ToInt32(basic, 16) == pid) return BitConverter.ToInt32(basic, 20);
            return 0;
        }
        catch { return 0; }
        finally { Native.CloseHandle(handle); }
    }

    private static bool TryReadPointer(IntPtr handle, byte[] bytes, int offset, int size, out long value)
    {
        value = 0;
        if (offset < 0 || offset + size > bytes.Length) return false;
        value = size == 8 ? BitConverter.ToInt64(bytes, offset) : BitConverter.ToUInt32(bytes, offset);
        return value != 0;
    }

    private static bool TryReadPointerValue(IntPtr handle, long address, int size, out long value)
    {
        value = 0;
        var bytes = new byte[size];
        if (!Native.ReadProcessMemory(handle, new IntPtr(address), bytes, size, out _)) return false;
        return TryReadPointer(handle, bytes, 0, size, out value);
    }

    private static string? ReadUnicodeString(IntPtr handle, long address, int pointerSize)
    {
        var header = new byte[pointerSize == 8 ? 16 : 8];
        if (!Native.ReadProcessMemory(handle, new IntPtr(address), header, header.Length, out _)) return null;

        int length = BitConverter.ToUInt16(header, 0);
        long buffer = pointerSize == 8 ? BitConverter.ToInt64(header, 8) : BitConverter.ToUInt32(header, 4);
        if (length <= 0 || length > 32768 || buffer == 0) return null;

        var chars = new byte[length];
        if (!Native.ReadProcessMemory(handle, new IntPtr(buffer), chars, length, out int read) || read != length)
            return null;
        return Encoding.Unicode.GetString(chars);
    }

    private static class Native
    {
        [DllImport("kernel32.dll")] internal static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] internal static extern bool ReadProcessMemory(IntPtr handle, IntPtr address, byte[] buffer, int size, out int read);
        [DllImport("ntdll.dll")] internal static extern int NtQueryInformationProcess(IntPtr handle, int infoClass, byte[] buffer, int size, out int returnedLength);
    }
}

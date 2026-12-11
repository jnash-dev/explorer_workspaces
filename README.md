<p align="center">
  <img src="assets/icon.svg" width="128" height="128" alt="Explorer Workspaces icon" />
</p>

<h1 align="center">Explorer Workspaces</h1>

<p align="center">
  A lightweight Windows 11 workspace manager for File Explorer folders, commands, and launch presets.
</p>

<p align="center">
  Group related folders into named, color-coded workspaces (like browser tab groups) and reopen your whole mod/dev setup fast.
</p>

---

## Why

When you're modding a game or building an app, one "project" is usually spread across multiple folders (source, tools, assets, builds, logs, docs). Explorer Workspaces lets you save those as one workspace and open them together.

## Features

- **Workspace groups**: named, color-coded workspaces (pin, reorder, search/filter, duplicate, rename, delete).
- **Open All as tabs**: opens workspace folders in a single Windows 11 File Explorer window as tabs (best-effort).
- **Snapshot open Explorer tabs**: capture currently open Explorer folders/tabs into the selected workspace.
- **Snapshot Windows Terminal tabs**: capture open terminal tabs with their working directory and shell command pre-filled; **Relaunch Terminal Tabs** reopens them all at once. Each tab can be edited individually via **Edit...**.
- **Per-item actions**: Open / Run, Open in Explorer, Open in Terminal, Open in VS Code, Reveal in Explorer, Copy Path, Edit, Set Color, Remove.
- **Launch presets / actions**: save terminal commands, programs, and URLs per workspace.
  - **Launch All Presets** to restore your setup after reboot.
  - **Run Preset** to run the selected item/action.
- **Terminal preset support**: opens Windows Terminal tabs (`wt.exe`) and runs the saved command in the selected working directory (PowerShell fallback).
- **Drag & drop + reorder**: drop folders/files into a workspace and reorder items/workspaces.
- **Explorer right-click integration** (per-user, no admin): add folders/files from Explorer context menu.
- **Dark / Light mode** with a modern Windows 11-style UI.
- **Global hotkey** (default `Win+Shift+E`) to show/focus the app; hotkey is remappable in Settings.
- **Tray behavior**: tray icon quick-launch menu + optional minimize-to-tray on focus loss.
- **Start with Windows** setting (per-user startup registration).
- **Import/Export** JSON backup/restore.
- **Status details**: shows item type and missing-path/dir issues.

## Build / Run

```powershell
cd explorer-workspaces
dotnet build -c Release
.\bin\Release\net11.0-windows\ExplorerWorkspaces.exe
```

Or use the included script:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## Explorer context menu install

```powershell
powershell -ExecutionPolicy Bypass -File .\Install-ExplorerIntegration.ps1
powershell -ExecutionPolicy Bypass -File .\Uninstall-ExplorerIntegration.ps1
```

On Windows 11, classic context-menu entries may appear under **Show more options**.

## CLI

```text
ExplorerWorkspaces.exe --add "C:\Path\To\Folder" [--workspace "Workspace Name"]
ExplorerWorkspaces.exe --add-pick "C:\Path\To\Folder"
ExplorerWorkspaces.exe --open-workspace "Workspace Name"
```

## Settings

- **Start with Windows** (per-user `HKCU\...\Run` registration)
- **Minimize to system tray on focus loss**
- **Global hotkey remap** (supports modifier combos like `Win+Shift+E`, `Ctrl+Alt+W`)

## Data

`%LOCALAPPDATA%\ExplorerWorkspaces\workspaces.json`

## Notes

- Open-all-as-tabs is best-effort (Windows 11 has no stable public "open folder as tab" API). It opens the first folder, then creates/navigates Explorer tabs in the same window.
- This is a companion manager + context-menu integration (not an in-process shell extension), so it's safe and easy to remove.
- Terminal presets execute saved commands; review imported/shared workspace JSON before running actions.

# Explorer Workspaces (Windows 11)

A lightweight workspace manager for File Explorer folders. It lets you group related folders into named, color-coded workspaces (similar to tab groups in Chromium browsers) and open them together — useful for game modding and app development.

## Features

- **Workspace groups**: named, color-coded workspaces (e.g. "Battlefield 1943 Mod", "Game Tools Dev").
- **Open All as tabs**: opens the workspace in a single Explorer window as tabs (Windows 11 Explorer tabs).
- **Snapshot open Explorer tabs**: capture currently open Explorer folders/tabs into the selected workspace.
- **Per-item quick actions**: Open in Explorer, Open in Terminal, Open in VS Code, Reveal in Explorer, Copy Path.
- **Drag & drop**: drag folders/files from Explorer into a workspace.
- **Explorer right-click integration**: add folders/files from Explorer context menu ("Quick Capture" or "Pick workspace").
- **Missing-path indicator**: shows when a saved path no longer exists.
- **Search/filter**: filter workspaces by name/description.
- **Pin workspaces**: pinned workspaces sort to the top.
- **Tray icon**: quick-launch workspaces from the system tray menu.
- **Import/Export**: JSON backup/restore.
- **Per-user, no admin**: settings/context-menu integration stored under HKCU / %LOCALAPPDATA%.

## Build / run

```powershell
cd explorer-workspaces
dotnet build -c Release
.\bin\Release\net11.0-windows\ExplorerWorkspaces.exe
```

## Explorer context menu install

```powershell
powershell -ExecutionPolicy Bypass -File .\explorer-workspaces\Install-ExplorerIntegration.ps1
powershell -ExecutionPolicy Bypass -File .\explorer-workspaces\Uninstall-ExplorerIntegration.ps1
```

On Windows 11, classic context-menu entries may appear under **Show more options**.

## CLI

```text
ExplorerWorkspaces.exe --add "C:\Path\To\Folder" [--workspace "Workspace Name"]
ExplorerWorkspaces.exe --add-pick "C:\Path\To\Folder"
ExplorerWorkspaces.exe --open-workspace "Workspace Name"
```

## Data

`%LOCALAPPDATA%\ExplorerWorkspaces\workspaces.json`

## Notes

- Open-all-as-tabs is best-effort (Windows 11 has no stable public "open folder as tab" API). It opens the first folder, then creates/navigates Explorer tabs in the same window; falls back to normal open if needed.
- This is a companion manager + context-menu integration (not an in-process shell extension), so it's safe and easy to remove.

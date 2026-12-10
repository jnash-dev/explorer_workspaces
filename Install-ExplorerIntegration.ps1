param(
    [string]$ExePath = ""
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($ExePath)) {
    # Default to the Release build next to this script.
    $ExePath = Join-Path $PSScriptRoot "bin\Release\net11.0-windows\ExplorerWorkspaces.exe"
}

$ExePath = (Resolve-Path -LiteralPath $ExePath).Path
if (-not (Test-Path -LiteralPath $ExePath)) {
    throw "ExplorerWorkspaces.exe not found at: $ExePath"
}

function Ensure-Key([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -Path $Path -Force | Out-Null }
}

function Set-Default([string]$Path, [string]$Value) {
    Ensure-Key $Path
    New-ItemProperty -Path $Path -Name "(default)" -Value $Value -PropertyType String -Force | Out-Null
}

function Set-Prop([string]$Path, [string]$Name, [string]$Value) {
    Ensure-Key $Path
    New-ItemProperty -Path $Path -Name $Name -Value $Value -PropertyType String -Force | Out-Null
}

function Install-CascadingMenu([string]$Root, [string]$Token) {
    # Root menu
    Ensure-Key $Root
    Set-Default $Root ""
    Set-Prop $Root "MUIVerb" "Explorer Workspaces"
    Set-Prop $Root "Icon" "`"$ExePath`""
    Set-Prop $Root "SubCommands" ""
    # Optional: show only on shift+right-click? No - we want it visible.
    # Remove legacy flat command value if present
    Remove-ItemProperty -Path $Root -Name "MultiSelectModel" -ErrorAction SilentlyContinue

    $shell = Join-Path $Root "shell"
    Ensure-Key $shell

    # 1) Quick capture
    $quick = Join-Path $shell "01quick"
    Set-Prop $quick "MUIVerb" "Add to Quick Captures"
    Set-Prop $quick "Icon" "`"$ExePath`""
    Set-Default (Join-Path $quick "command") "`"$ExePath`" --add `"$Token`""

    # 2) Pick workspace
    $pick = Join-Path $shell "02pick"
    Set-Prop $pick "MUIVerb" "Add to Workspace..."
    Set-Default (Join-Path $pick "command") "`"$ExePath`" --add-pick `"$Token`""

    # 3) Open manager
    $open = Join-Path $shell "03open"
    Set-Prop $open "MUIVerb" "Open Explorer Workspaces"
    Set-Prop $open "CommandFlags" "0x20"  # separator before this item (REG_DWORD would be better, but string is harmlessly ignored; set below)
    # set CommandFlags as DWORD properly
    New-ItemProperty -Path $open -Name "CommandFlags" -Value 32 -PropertyType DWord -Force | Out-Null
    Set-Default (Join-Path $open "command") "`"$ExePath`""
}

# Per-user context menu entries (no admin required).
# Folders
Install-CascadingMenu "HKCU:\Software\Classes\Directory\shell\ExplorerWorkspaces" "%1"
# Folder background (right-click empty area inside a folder)
Install-CascadingMenu "HKCU:\Software\Classes\Directory\Background\shell\ExplorerWorkspaces" "%V"
# Files / items
Install-CascadingMenu "HKCU:\Software\Classes\*\shell\ExplorerWorkspaces" "%1"

Write-Host "Installed Explorer context menu entries."
Write-Host "  Exe: $ExePath"
Write-Host ""
Write-Host "Added menus for:"
Write-Host "  - Folders (right-click a folder)"
Write-Host "  - Files/items (right-click a file)"
Write-Host "  - Folder background (right-click empty space inside a folder)"
Write-Host ""
Write-Host "Menu actions:"
Write-Host "  - Add to Quick Captures"
Write-Host "  - Add to Workspace... (choose workspace)"
Write-Host "  - Open Explorer Workspaces"
Write-Host ""
Write-Host "Note: On Windows 11, classic context-menu entries may appear under 'Show more options'."
Write-Host "      Explorer may need to be restarted to pick up changes."

$ErrorActionPreference = "Stop"

$paths = @(
    "HKCU:\Software\Classes\Directory\shell\ExplorerWorkspaces",
    "HKCU:\Software\Classes\Directory\Background\shell\ExplorerWorkspaces",
    "HKCU:\Software\Classes\*\shell\ExplorerWorkspaces"
)

foreach ($p in $paths) {
    if (Test-Path -LiteralPath $p) {
        Remove-Item -LiteralPath $p -Recurse -Force
        Write-Host "Removed: $p"
    } else {
        Write-Host "Not present: $p"
    }
}

Write-Host "Explorer context menu integration removed."

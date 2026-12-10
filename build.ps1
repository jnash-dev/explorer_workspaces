param(
    [ValidateSet("Debug","Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $projectDir "ExplorerWorkspaces.csproj"

Write-Host "Building ExplorerWorkspaces ($Configuration)..." -ForegroundColor Cyan
dotnet build $project -c $Configuration

$exe = Join-Path $projectDir "bin\$Configuration\net11.0-windows\ExplorerWorkspaces.exe"
if (Test-Path $exe) {
    Write-Host "Build output: $exe" -ForegroundColor Green
} else {
    Write-Warning "Build completed but exe not found at expected path: $exe"
}

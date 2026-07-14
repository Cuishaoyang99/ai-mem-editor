# 将 migration-backup 包导入项目内 migration-backup/imported/ 并生成 docs/history/
param(
    [Parameter(Mandatory = $true)]
    [string]$BackupFolder,
    [string]$ProjectRoot = "",
    [switch]$SkipExport
)

$ErrorActionPreference = "Stop"
if (-not $ProjectRoot) {
    $ProjectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
}

if (-not (Test-Path $BackupFolder)) {
    throw "Backup folder not found: $BackupFolder"
}

$BackupFolder = (Resolve-Path $BackupFolder).Path
$importName = Split-Path $BackupFolder -Leaf
$importedRoot = Join-Path $ProjectRoot "migration-backup\imported"
$dest = Join-Path $importedRoot $importName

$hasManifest = Test-Path (Join-Path $BackupFolder "manifest.json")
$hasCursor = Test-Path (Join-Path $BackupFolder "cursor-project")
$hasPlans = Test-Path (Join-Path $BackupFolder "cursor-plans")
if (-not $hasManifest -and -not $hasCursor -and -not $hasPlans) {
    throw "Invalid backup: need manifest.json or cursor-project/ or cursor-plans/"
}

Write-Host "=== Import backup to project ===" -ForegroundColor Cyan
Write-Host "Source: $BackupFolder"
Write-Host "Dest:   $dest"

if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
New-Item -ItemType Directory -Force -Path $dest | Out-Null

foreach ($item in @("manifest.json", "cursor-project", "cursor-plans", "GameMemTool-AppData", "GameMemTool-source.zip")) {
    $src = Join-Path $BackupFolder $item
    if (Test-Path $src) {
        Copy-Item $src (Join-Path $dest $item) -Recurse -Force
        Write-Host "  Copied: $item" -ForegroundColor Green
    }
}

if (-not $SkipExport) {
    $exportScript = Join-Path $PSScriptRoot "export-history-md.ps1"
    & $exportScript -ProjectRoot $ProjectRoot -ImportedDir $dest
}

Write-Host ""
Write-Host "Import complete. History MD: $ProjectRoot\docs\history\README.md" -ForegroundColor Cyan

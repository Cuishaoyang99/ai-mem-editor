# 旧电脑：打包源码 + AppData + Cursor 开发记录
param(
    [string]$OutputDir = "",
    [switch]$SkipCursor,
    [switch]$SkipAppData,
    [switch]$ExportHistory
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $OutputDir) {
    $OutputDir = Join-Path $Root "migration-backup"
}
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$Out = Join-Path $OutputDir $stamp
New-Item -ItemType Directory -Force -Path $Out | Out-Null

Write-Host "=== GameMemTool migration backup ===" -ForegroundColor Cyan
Write-Host "Output: $Out"

# 1. Source zip (exclude build artifacts)
$sourceZip = Join-Path $Out "GameMemTool-source.zip"
$excludeDirs = @("client\bin", "client\obj", "bin", "migration-backup", ".git")
$tempSource = Join-Path $env:TEMP "gme-source-$stamp"
if (Test-Path $tempSource) { Remove-Item $tempSource -Recurse -Force }
New-Item -ItemType Directory -Force -Path $tempSource | Out-Null

Write-Host "Copying source (excluding build dirs)..."
robocopy $Root $tempSource /E /XD $excludeDirs /NFL /NDL /NJH /NJS /nc /ns /np | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy failed: $LASTEXITCODE" }

Compress-Archive -Path (Join-Path $tempSource "*") -DestinationPath $sourceZip -Force
Remove-Item $tempSource -Recurse -Force
Write-Host "  Source: $sourceZip" -ForegroundColor Green

# 2. AppData
if (-not $SkipAppData) {
    $appDataSrc = Join-Path $env:APPDATA "GameMemTool"
    $appDataDst = Join-Path $Out "GameMemTool-AppData"
    if (Test-Path $appDataSrc) {
        Copy-Item $appDataSrc $appDataDst -Recurse -Force
        Write-Host "  AppData: $appDataDst" -ForegroundColor Green
    } else {
        Write-Host "  AppData: (not found, skipped)" -ForegroundColor Yellow
    }
}

# 3. Cursor project + plans
if (-not $SkipCursor) {
    $cursorProject = Join-Path $env:USERPROFILE ".cursor\projects\c-Users-Administrator-Desktop-project"
    $cursorPlans = Join-Path $env:USERPROFILE ".cursor\plans"
    if (Test-Path $cursorProject) {
        $dst = Join-Path $Out "cursor-project"
        Copy-Item $cursorProject $dst -Recurse -Force
        Write-Host "  Cursor project: $dst" -ForegroundColor Green
    } else {
        Write-Host "  Cursor project: (not found at expected path)" -ForegroundColor Yellow
        Write-Host "    Expected: $cursorProject"
    }
    if (Test-Path $cursorPlans) {
        $planDst = Join-Path $Out "cursor-plans"
        New-Item -ItemType Directory -Force -Path $planDst | Out-Null
        Get-ChildItem $cursorPlans -Filter "*.plan.md" | Where-Object {
            $_.Name -match "阶段|内存工具|hook|Hook|dll|CE|ce风格|下一扫|扫描卡顿|悬停帮助|迁移"
        } | ForEach-Object { Copy-Item $_.FullName $planDst -Force }
        Write-Host "  Cursor plans (filtered): $planDst" -ForegroundColor Green
    }
}

# Manifest
$manifest = @{
    createdAt = (Get-Date -Format "o")
    sourcePath = $Root
    recommendedRestorePath = "C:\Users\Administrator\Desktop\project\数据修改"
    cursorProjectId = "c-Users-Administrator-Desktop-project"
    files = @{
        sourceZip = (Split-Path $sourceZip -Leaf)
        appData = "GameMemTool-AppData"
        cursorProject = "cursor-project"
        cursorPlans = "cursor-plans"
    }
} | ConvertTo-Json -Depth 4
$manifest | Set-Content (Join-Path $Out "manifest.json") -Encoding UTF8

Write-Host ""
Write-Host "Backup complete: $Out" -ForegroundColor Cyan
Write-Host "Copy this entire folder to the new PC, then run restore-new-pc.ps1"

if ($ExportHistory) {
    $importScript = Join-Path $PSScriptRoot "import-backup.ps1"
    & $importScript -BackupFolder $Out -ProjectRoot $Root
    Write-Host "History MD exported to docs/history/README.md" -ForegroundColor Green
}

# 新电脑：从 migration-backup 恢复源码、AppData、Cursor 记录
param(
    [Parameter(Mandatory = $true)]
    [string]$BackupFolder,
    [string]$ProjectPath = "C:\Users\Administrator\Desktop\project\数据修改",
    [switch]$SamePath,
    [switch]$SkipCursor,
    [switch]$SkipAppData,
    [switch]$SkipExtract
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $BackupFolder)) {
    throw "Backup folder not found: $BackupFolder"
}

Write-Host "=== GameMemTool migration restore ===" -ForegroundColor Cyan
Write-Host "Backup: $BackupFolder"
Write-Host "Project path: $ProjectPath"

# 1. Extract source
$sourceZip = Get-ChildItem $BackupFolder -Filter "GameMemTool-source.zip" | Select-Object -First 1
if (-not $SkipExtract -and $sourceZip) {
    $parent = Split-Path $ProjectPath -Parent
    if (-not (Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
    if (Test-Path $ProjectPath) {
        Write-Host "Project path already exists: $ProjectPath" -ForegroundColor Yellow
        Write-Host "Extracting will merge/overwrite files in existing folder."
    } else {
        New-Item -ItemType Directory -Force -Path $ProjectPath | Out-Null
    }
    Expand-Archive -Path $sourceZip.FullName -DestinationPath $ProjectPath -Force
    Write-Host "  Extracted source to $ProjectPath" -ForegroundColor Green
} elseif (-not $sourceZip) {
    Write-Host "  No source zip found; use git clone if you pushed to remote." -ForegroundColor Yellow
}

# 2. AppData
if (-not $SkipAppData) {
    $appDataSrc = Join-Path $BackupFolder "GameMemTool-AppData"
    $appDataDst = Join-Path $env:APPDATA "GameMemTool"
    if (Test-Path $appDataSrc) {
        New-Item -ItemType Directory -Force -Path $appDataDst | Out-Null
        Copy-Item (Join-Path $appDataSrc "*") $appDataDst -Recurse -Force
        Write-Host "  Restored AppData to $appDataDst" -ForegroundColor Green
    }
}

# 3. Cursor
if (-not $SkipCursor) {
    $cursorProjectSrc = Join-Path $BackupFolder "cursor-project"
    $cursorPlansSrc = Join-Path $BackupFolder "cursor-plans"
    $cursorRoot = Join-Path $env:USERPROFILE ".cursor"
    New-Item -ItemType Directory -Force -Path (Join-Path $cursorRoot "projects") | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $cursorRoot "plans") | Out-Null

    if ($SamePath -and (Test-Path $cursorProjectSrc)) {
        $dst = Join-Path $cursorRoot "projects\c-Users-Administrator-Desktop-project"
        Copy-Item $cursorProjectSrc $dst -Recurse -Force
        Write-Host "  Restored Cursor project (same-path mode): $dst" -ForegroundColor Green
    } elseif (Test-Path $cursorProjectSrc) {
        Write-Host "  Cursor transcripts backup at: $cursorProjectSrc" -ForegroundColor Yellow
        Write-Host "  Open project in Cursor first, then copy agent-transcripts into the new project folder."
        Write-Host "  Or re-run with -SamePath if project is at: C:\Users\Administrator\Desktop\project\数据修改"
    }

    if (Test-Path $cursorPlansSrc) {
        Get-ChildItem $cursorPlansSrc -Filter "*.plan.md" | ForEach-Object {
            Copy-Item $_.FullName (Join-Path $cursorRoot "plans\$($_.Name)") -Force
        }
        Write-Host "  Restored Cursor plans to $($cursorRoot)\plans" -ForegroundColor Green
    }
}

Write-Host ""
Write-Host "Next steps:" -ForegroundColor Cyan
Write-Host "  1. Install VS2022 (C++ desktop) + .NET 9 SDK + Cursor"
Write-Host "  2. Open folder in Cursor: $ProjectPath"
Write-Host "  3. Run: powershell -File scripts\migration\verify-new-pc.ps1"
Write-Host "  4. If Cursor chat not restored: @docs/history/README.md in a new chat"

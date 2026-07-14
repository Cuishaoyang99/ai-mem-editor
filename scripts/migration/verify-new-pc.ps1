# 新电脑：验证环境与编译
param(
    [string]$ProjectRoot = ""
)

$ErrorActionPreference = "Stop"
if (-not $ProjectRoot) {
    $ProjectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
}

Write-Host "=== GameMemTool new-PC verification ===" -ForegroundColor Cyan
Write-Host "Project: $ProjectRoot"

$ok = $true

function Test-CommandExists($name) {
    $c = Get-Command $name -ErrorAction SilentlyContinue
    if ($c) { Write-Host "  [OK] $name" -ForegroundColor Green; return $true }
    Write-Host "  [MISSING] $name" -ForegroundColor Red
    return $false
}

Write-Host "`nTools:"
$ok = (Test-CommandExists "dotnet") -and $ok
$ok = (Test-CommandExists "git") -and $ok

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (Test-Path $vswhere) {
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property displayName 2>$null
    if ($vs) { Write-Host "  [OK] Visual Studio: $vs" -ForegroundColor Green }
    else { Write-Host "  [MISSING] VS2022 C++ workload" -ForegroundColor Red; $ok = $false }
} else {
    Write-Host "  [MISSING] Visual Studio Installer" -ForegroundColor Red
    $ok = $false
}

Write-Host "`nAppData:"
$appData = Join-Path $env:APPDATA "GameMemTool"
if (Test-Path $appData) {
    Get-ChildItem $appData | ForEach-Object { Write-Host "  - $($_.Name)" }
} else {
    Write-Host "  (empty — restore from backup or configure AI settings)" -ForegroundColor Yellow
}

Write-Host "`nBuild:"
Push-Location $ProjectRoot
try {
    & powershell -ExecutionPolicy Bypass -File (Join-Path $ProjectRoot "build.ps1") -Arch x64
    if ($LASTEXITCODE -ne 0) { $ok = $false }
} finally {
    Pop-Location
}

$exe = Join-Path $ProjectRoot "client\bin\Release\net9.0-windows\GameMemTool.exe"
if (Test-Path $exe) {
    Write-Host "`n  [OK] $exe" -ForegroundColor Green
} else {
    Write-Host "`n  [FAIL] EXE not found" -ForegroundColor Red
    $ok = $false
}

if ($ok) {
    Write-Host "`nVerification PASSED. Run GameMemTool.exe as Administrator." -ForegroundColor Green
    exit 0
} else {
    Write-Host "`nVerification FAILED. See README.md and docs/迁移指南.md" -ForegroundColor Red
    exit 1
}

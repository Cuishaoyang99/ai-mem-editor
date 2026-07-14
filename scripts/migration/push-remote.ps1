# 推送到私有远程仓库（在旧电脑执行一次）
# 用法: powershell -File scripts\migration\push-remote.ps1 -RemoteUrl "https://github.com/you/repo.git"

param(
    [Parameter(Mandatory = $true)]
    [string]$RemoteUrl
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Push-Location $Root

if (-not (Test-Path ".git")) {
    git init
    git branch -M main
}

git add .
$status = git status --porcelain
if ($status) {
    git commit -m "Initial commit: GameMemTool phase 1-6 with migration tooling"
}

$remotes = git remote
if ($remotes -contains "origin") {
    git remote set-url origin $RemoteUrl
} else {
    git remote add origin $RemoteUrl
}

git push -u origin main
Write-Host "Pushed to $RemoteUrl" -ForegroundColor Green
Pop-Location

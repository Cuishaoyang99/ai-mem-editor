# Build HeapGoldTarget.exe (x64 console) for pointer-chain restart tests.
param(
    [ValidateSet("x64")]
    [string]$Arch = "x64"
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutDir = Join-Path $Root "bin\$Arch"
$BuildDir = Join-Path $Root "build-$Arch"

$vcvars = @(
    "C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\VC\Auxiliary\Build\vcvarsall.bat"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $vcvars) { throw "MSVC not found (need VS2022/2019 with C++ tools)" }

New-Item -ItemType Directory -Force -Path $OutDir, $BuildDir | Out-Null

$src = Join-Path $Root "main.cpp"
$exe = Join-Path $OutDir "HeapGoldTarget.exe"
$cmd = @"
call "$vcvars" amd64 && cl /nologo /EHsc /O2 /W3 /MD /DWIN32 /D_UNICODE /DUNICODE /Fo"$BuildDir\\" /Fe"$exe" "$src" /link /SUBSYSTEM:CONSOLE
"@

cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw "HeapGoldTarget build failed" }
Write-Host "Built: $exe"

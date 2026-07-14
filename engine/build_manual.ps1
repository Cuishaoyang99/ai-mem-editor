param(
    [ValidateSet("x64", "x86")]
    [string]$Arch = "x64"
)

$ErrorActionPreference = "Stop"
$EngineDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutDir = Join-Path (Split-Path -Parent $EngineDir) "bin\$Arch"
$BuildDir = Join-Path $EngineDir "build-manual-$Arch"

$vcvars = @(
    "C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\VC\Auxiliary\Build\vcvarsall.bat"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $vcvars) { throw "MSVC not found" }

New-Item -ItemType Directory -Force -Path $OutDir, $BuildDir | Out-Null

$vcArch = if ($Arch -eq "x86") { "x86" } else { "amd64" }
$srcFiles = @(
    "process_manager.cpp", "scan_helper.cpp", "memory_scanner.cpp", "disasm_helper.cpp",
    "breakpoint_manager.cpp", "inject_manager.cpp", "aob_scanner.cpp", "pointer_scanner.cpp",
    "gme_exports.cpp"
) | ForEach-Object { Join-Path $EngineDir "src\$_" }

$srcList = ($srcFiles | ForEach-Object { "`"$_`"" }) -join " "
$hookInc = "/I`"$(Join-Path (Split-Path -Parent $EngineDir) 'hook\include')`""
$cmd = @"
call "$vcvars" $vcArch && cl /nologo /EHsc /O2 /W3 /MD /DWIN32 /D_WINDOWS /DGME_EXPORTS /I"$EngineDir\include" /I"$EngineDir\src" $hookInc /Fo"$BuildDir\\" /LD $srcList /Fe"$OutDir\GameMemEngine.dll" /link /DLL psapi.lib dbghelp.lib
"@

cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Write-Host "Built: $OutDir\GameMemEngine.dll"

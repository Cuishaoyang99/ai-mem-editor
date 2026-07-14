param(
    [ValidateSet("x64", "x86")]
    [string]$Arch = "x64"
)

$ErrorActionPreference = "Stop"
$HookDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent $HookDir
$OutDir = Join-Path $Root "bin\$Arch"
$BuildDir = Join-Path $HookDir "build-$Arch"
$DetoursSrc = Join-Path $Root "engine\third_party\detours\src"

$vcvars = @(
    "C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvarsall.bat",
    "C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\VC\Auxiliary\Build\vcvarsall.bat"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $vcvars) { throw "MSVC not found" }

New-Item -ItemType Directory -Force -Path $OutDir, $BuildDir | Out-Null

$vcArch = if ($Arch -eq "x86") { "x86" } else { "amd64" }
$disol = if ($Arch -eq "x86") { "disolx86.cpp" } else { "disolx64.cpp" }

$detoursFiles = @(
    "detours.cpp", "modules.cpp", "disasm.cpp", "image.cpp", "creatwth.cpp", $disol
) | ForEach-Object { Join-Path $DetoursSrc $_ }

$hookFiles = @(
    "hook_main.cpp", "gdi_hooks.cpp", "inline_hooks.cpp", "ipc_shared.cpp"
) | ForEach-Object { Join-Path $HookDir "src\$_" }

$detList = ($detoursFiles | ForEach-Object { "`"$_`"" }) -join " "
$hookList = ($hookFiles | ForEach-Object { "`"$_`"" }) -join " "
$inc = "/I`"$HookDir\include`" /I`"$HookDir\src`" /I`"$DetoursSrc`" /I`"$Root\engine\include`""
$cmd = @"
call "$vcvars" $vcArch && cl /nologo /EHsc /O2 /W3 /MD /DWIN32 /D_WINDOWS /DGME_HOOK_EXPORTS $inc /Fo"$BuildDir\\" /c $detList $hookList && lib /nologo /OUT:"$BuildDir\detours.lib" "$BuildDir\detours.obj" "$BuildDir\modules.obj" "$BuildDir\disasm.obj" "$BuildDir\image.obj" "$BuildDir\creatwth.obj" "$BuildDir\$($disol.Replace('.cpp','.obj'))" && cl /nologo /EHsc /O2 /W3 /MD /DWIN32 /D_WINDOWS /DGME_HOOK_EXPORTS $inc /Fo"$BuildDir\\" /LD $hookList /Fe"$OutDir\GameMemHook.dll" /link /DLL "$BuildDir\detours.lib" gdi32.lib user32.lib kernel32.lib
"@

cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw "Hook build failed" }
Write-Host "Built: $OutDir\GameMemHook.dll"

# Build GameMemEngine + GameMemHook + Client
param(
    [ValidateSet("x64", "x86", "all")]
    [string]$Arch = "x64",
    [switch]$SkipClient
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path

function Build-Engine($a) {
    & (Join-Path $Root "engine\build_manual.ps1") -Arch $a
}

function Build-Hook($a) {
    & (Join-Path $Root "hook\build_hook.ps1") -Arch $a
}

if ($Arch -eq "all" -or $Arch -eq "x64") {
    Build-Engine "x64"
    Build-Hook "x64"
}
if ($Arch -eq "all" -or $Arch -eq "x86") {
    Build-Engine "x86"
    Build-Hook "x86"
}

if (-not $SkipClient) {
    dotnet build (Join-Path $Root "client\GameMemTool.csproj") -c Release
    $out = Join-Path $Root "client\bin\Release\net9.0-windows"
    # Client defaults to x64; never copy x86 DLLs into the same output folder.
    $clientArch = "x64"
    $dll = Join-Path $Root "bin\$clientArch\GameMemEngine.dll"
    $hook = Join-Path $Root "bin\$clientArch\GameMemHook.dll"
    if (Test-Path $dll) { Copy-Item $dll $out -Force; Write-Host "Copied Engine $clientArch to $out" }
    if (Test-Path $hook) {
        try {
            Copy-Item $hook $out -Force -ErrorAction Stop
            Write-Host "Copied Hook $clientArch to $out (optional; client no longer injects)"
        } catch {
            Write-Warning "Skipped Hook DLL copy (file locked or in use): $($_.Exception.Message)"
        }
    }
    if ($Arch -eq "all") {
        Write-Host "Note: x86 DLLs are in bin\x86 only. Use a separate x86 client build if needed."
    }
}

Write-Host "All done."

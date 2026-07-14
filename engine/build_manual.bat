@echo off
setlocal enabledelayedexpansion

set "ROOT=%~dp0"
set "OUT=%ROOT%..\bin"

set "VS2022=C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvarsall.bat"
if not exist "%VS2022%" (
    set "VS2022=C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\VC\Auxiliary\Build\vcvarsall.bat"
)

if /I "%1"=="x86" (
    set "ARCH=x86"
    set "VCARCH=x86"
) else (
    set "ARCH=x64"
    set "VCARCH=amd64"
)

call "%VS2022%" %VCARCH%
if errorlevel 1 (
    echo Failed to initialize MSVC environment
    exit /b 1
)

set "SRC=%ROOT%src"
set "INC=%ROOT%include"
set "BUILDDIR=%ROOT%build-manual-%ARCH%"
set "BINDIR=%OUT%\%ARCH%"

if not exist "%BINDIR%" mkdir "%BINDIR%"
if not exist "%BUILDDIR%" mkdir "%BUILDDIR%"

cl /nologo /EHsc /O2 /W3 /MD /DWIN32 /D_WINDOWS /DGME_EXPORTS /I"%INC%" /I"%SRC%" /Fo"%BUILDDIR%\\" /Fd"%BUILDDIR%\\" /LD ^
  "%SRC%\process_manager.cpp" ^
  "%SRC%\memory_scanner.cpp" ^
  "%SRC%\disasm_helper.cpp" ^
  "%SRC%\breakpoint_manager.cpp" ^
  "%SRC%\gme_exports.cpp" ^
  /Fe"%BINDIR%\GameMemEngine.dll" ^
  /link /DLL psapi.lib dbghelp.lib

if errorlevel 1 exit /b 1
echo Built %BINDIR%\GameMemEngine.dll
endlocal

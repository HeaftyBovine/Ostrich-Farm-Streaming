@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
title Ostrich Farm launcher

rem --- .NET 10: the runtime is enough while the pre-built game is present ---
set "PREBUILT=game\.godot\mono\temp\bin\Debug\OstrichFarm.dll"
set "SDK="
where dotnet >nul 2>nul
if errorlevel 1 goto nodotnet
dotnet --list-sdks 2>nul | findstr /b /c:"10." >nul
if not errorlevel 1 set "SDK=1"
if defined SDK goto findgodot
if not exist "%PREBUILT%" goto nodotnet
dotnet --list-runtimes | findstr /c:"Microsoft.NETCore.App 10." >nul
if errorlevel 1 goto nodotnet

:findgodot
rem --- Godot 4.8 (.NET): GODOT variable, or unzipped into the "godot" folder here ---
if not defined GODOT for /r "godot" %%F in (Godot_v4.8*mono_win64.exe) do if exist "%%F" set "GODOT=%%F"
if not defined GODOT goto nogodot
if not exist "%GODOT%" goto nogodot

if not defined SDK goto run
echo Building...
dotnet build "game\OstrichFarm.csproj" -v q -nologo
if errorlevel 1 goto failed
if not exist "game\.godot\imported" (
  echo Importing models, first start only...
  "%GODOT%" --headless --path game --import
)
:run
start "" "%GODOT%" --path game %*
exit /b 0

:nodotnet
echo The .NET 10 SDK (x64) is missing. Get it from https://dotnet.microsoft.com/download/dotnet/10.0
pause & exit /b 1
:nogodot
echo Godot 4.8 with .NET support was not found.
echo Download the Windows ".NET" build from https://godotengine.org/download/windows
echo and unzip it into a folder named "godot" next to this file. It must contain Godot_v4.8-stable_mono_win64.exe
echo and the GodotSharp folder.
pause & exit /b 1
:failed
echo The build failed. The messages above say why. The first build needs internet access.
pause & exit /b 1

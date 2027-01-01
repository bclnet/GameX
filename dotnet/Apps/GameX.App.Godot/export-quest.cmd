@echo off
setlocal
rem MedSchoolX / ScriptLib Quest path: Godot Android arm64 export, then adb install.
rem Needs Godot 4.8 Android export templates, Android SDK platform-tools, OpenJDK 17.
if "%GODOT%"=="" set "GODOT=%ProgramFiles%\Godot_v4.8\Godot_v4.8-beta1_mono_win64.exe"
set "ROOT=%~dp0"
if not exist "%ROOT%_build" mkdir "%ROOT%_build"
"%GODOT%" --headless --path "%ROOT%." --export-debug "Quest (Android arm64)" "%ROOT%_build\gamex_uo_quest.apk"
if errorlevel 1 exit /b 1
adb devices
adb install -r "%ROOT%_build\gamex_uo_quest.apk"

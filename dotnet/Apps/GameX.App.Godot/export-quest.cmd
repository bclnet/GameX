@echo off
setlocal
rem GameX / ScriptLib Quest path: Godot Android arm64 export, then adb install.
rem Needs Godot 4.8.stable.mono Android export templates, Android SDK, and a JDK with bin\java.exe.
if "%JAVA_HOME%"=="" set "JAVA_HOME=C:\Program Files\Microsoft\jdk-21.0.13.102-hotspot"
if "%ANDROID_HOME%"=="" set "ANDROID_HOME=%LOCALAPPDATA%\Android\Sdk"
if "%ANDROID_SDK_ROOT%"=="" set "ANDROID_SDK_ROOT=%ANDROID_HOME%"
if "%GODOT%"=="" set "GODOT=%ProgramFiles%\Godot_v4.8\Godot_v4.8-stable_mono_win64.exe"
powershell -NoProfile -Command "$p = Join-Path $env:APPDATA 'Godot\editor_settings-4.8.tres'; if (Test-Path $p) { $c = [IO.File]::ReadAllText($p); $c = $c -replace 'export/android/java_sdk_path = \"[^\"]*\"','export/android/java_sdk_path = \"C:/Program Files/Microsoft/jdk-21.0.13.102-hotspot\"'; $c = $c -replace 'export/android/debug_keystore = \"[^\"]*\"','export/android/debug_keystore = \"C:/Users/smorey2/AppData/Roaming/Godot/keystores/debug.keystore\"'; [IO.File]::WriteAllText($p, $c) }"
set "TEMPLATES=%APPDATA%\Godot\export_templates\4.8.stable.mono\android_source.zip"
if not exist "%TEMPLATES%" (
  echo Missing Godot 4.8.stable.mono Android export templates:
  echo   %TEMPLATES%
  echo Download Godot_v4.8-stable_mono_export_templates.tpz from
  echo   https://github.com/godotengine/godot-builds/releases/tag/4.8-stable
  echo Extract the templates folder into %%APPDATA%%\Godot\export_templates\4.8.stable.mono\
  exit /b 1
)
set "ROOT=%~dp0"
pushd "%ROOT%..\.."
set "SolutionDir=%CD%\"
popd
if exist "%ROOT%android\build" rmdir /s /q "%ROOT%android\build"
if not exist "%ROOT%_build" mkdir "%ROOT%_build"
"%GODOT%" --headless --path "%ROOT%." --export-debug "Quest (Android arm64)" "%ROOT%_build\gamex_quest.apk"
if errorlevel 1 exit /b 1
adb devices
adb install -r "%ROOT%_build\gamex_quest.apk"

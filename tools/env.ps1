# Portable toolchain (nothing is installed in Windows). Dot-source from the other scripts.
$Root   = Split-Path $PSScriptRoot
$Outils = 'D:\claude\outils'
$env:DOTNET_ROOT = "$Outils\dotnet"
$env:PATH = "$Outils\dotnet;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$Dotnet = "$Outils\dotnet\dotnet.exe"
$Godot  = "$Outils\godot\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
$GodotConsole = "$Outils\godot\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"

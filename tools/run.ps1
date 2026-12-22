# Builds and starts the game.
. "$PSScriptRoot\env.ps1"
& $Dotnet build "$Root\game\Rado.csproj" -v q
if ($LASTEXITCODE -ne 0) { exit 1 }
if (-not (Test-Path "$Root\game\.godot\imported")) { & $GodotConsole --headless --path "$Root\game" --import | Out-Null }
Start-Process $Godot -ArgumentList '--path', "`"$Root\game`""

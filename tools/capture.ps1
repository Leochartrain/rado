# Takes one image of the game. Example: tools\capture.ps1 sunset -Hour 19.3 -Yaw 90 -Extra '--give'
param([string]$Name = 'shot', [int]$Seed = 7, [string]$Hour = '9', [string]$Yaw = '60', [string]$Pitch = '-8', [string]$At = '3', [string[]]$Extra = @())
. "$PSScriptRoot\env.ps1"
New-Item -ItemType Directory -Force "$Root\captures" | Out-Null
$out = "$Root\captures\$Name.png" -replace '\\', '/'
& $GodotConsole --path "$Root\game" --windowed --resolution 1280x720 -- "--capture=$out" "--seed=$Seed" "--hour=$Hour" "--yaw=$Yaw" "--pitch=$Pitch" "--at=$At" @Extra
